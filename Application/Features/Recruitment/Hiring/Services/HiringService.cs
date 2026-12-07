using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Auth.DTOs;
using MicroERP.Application.Features.Authorization.Auth.Interfaces;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Positions.Interfaces;
using MicroERP.Application.Features.Recruitment.Hiring.Interfaces;
using MicroERP.Application.Features.Recruitment.Applications.Interfaces;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Recruitment.Hiring.Services;

public class HiringService : IHiringService
{
    private readonly IApplicationDbContext _context;
    private readonly IPositionAssignmentLock _positionLock;
    private readonly IJobApplicationQueries _jobApplicationQueries;
    private readonly IJobVacancyService _jobVacancyService;
    private readonly IEmployeeQueries _employeeQueries;
    private readonly IPositionQueries _positionQueries;
    private readonly ILeaveBalanceGenerator _leaveBalanceGenerator;
    private readonly IdentityService _authService;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<HiringService> _logger;

    public HiringService(
        IApplicationDbContext context,
        IPositionAssignmentLock positionLock,
        IJobApplicationQueries jobApplicationQueries,
        IJobVacancyService jobVacancyService,
        IEmployeeQueries employeeQueries,
        IPositionQueries positionQueries,
        ILeaveBalanceGenerator leaveBalanceGenerator,
        IdentityService authService,
        IAuditService auditService,
        INotificationService notificationService,
        ICurrentUserService currentUser,
        ILogger<HiringService> logger)
    {
        _context = context;
        _positionLock = positionLock;
        _jobApplicationQueries = jobApplicationQueries;
        _jobVacancyService = jobVacancyService;
        _employeeQueries = employeeQueries;
        _positionQueries = positionQueries;
        _leaveBalanceGenerator = leaveBalanceGenerator;
        _authService = authService;
        _auditService = auditService;
        _notificationService = notificationService;
        _currentUser = currentUser;
        _logger = logger;
    }

    // TR_TRG_JobApplications_HiringCapacity rejects over-capacity hires
    // with SQL error 50001 (migration 20261011120000). Message aligned
    // with the application-level C2 capacity gate for consistency.
    private const int HiringCapacityTriggerErrorNumber = 50001;

    private const string HiringCapacityExceededMessage =
        "No available openings remain for this vacancy.";

    private static bool IsSqlTriggerRejection(
        Exception exception,
        int errorNumber)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Number == errorNumber)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<Result> HireAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default)
    {
        string? createdUserId = null;
        int? vacancyId = null;

        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    jobApplicationId,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (application.Status == ApplicationStatus.Hired)
                return Result.Failure(
                    "Job application is already hired.");

            if (application.Status != ApplicationStatus.Offer)
                return Result.Failure(
                    "Only applications with an accepted " +
                    "offer can be hired.");

            var offer =
                await _context.JobOffers
                    .Where(x =>
                        x.JobApplicationId ==
                            jobApplicationId &&
                        x.Status == OfferStatus.Accepted)
                    .OrderByDescending(x => x.CreatedOn)
                    .ThenByDescending(x => x.Id)
                    .FirstOrDefaultAsync(cancellationToken);

            if (offer is null)
                return Result.Failure(
                    "No accepted job offer found for " +
                    "this application.");

            if (offer.Salary <= 0)
                return Result.Failure(
                    "Offer salary must be greater than zero.");

            if (offer.StartDate == default)
                return Result.Failure(
                    "Offer start date is not valid.");

            var vacancy = application.JobVacancy;

            if (vacancy is null)
                return Result.Failure(
                    "Job vacancy not found.");

            vacancyId = vacancy.Id;

            var hiredCount =
                await _context.JobApplications
                    .CountAsync(
                        x =>
                            x.JobVacancyId == vacancy.Id &&
                            x.Status ==
                                ApplicationStatus.Hired,
                        cancellationToken);

            if (hiredCount >= vacancy.NumberOfOpenings)
                return Result.Failure(
                    "No available openings remain for " +
                    "this vacancy.");

            var candidate = application.Candidate;

            if (candidate is null)
                return Result.Failure(
                    "Job application candidate not found.");

            var phone = candidate.Phone?.Trim();

            if (string.IsNullOrWhiteSpace(phone))
                return Result.Failure(
                    "Candidate phone number is required " +
                    "to complete hiring.");

            if (phone.Length > 20)
                return Result.Failure(
                    "Candidate phone number must be 20 " +
                    "characters or fewer.");

            var phoneExists =
                await _employeeQueries.PhoneExistsAsync(
                    phone);

            if (phoneExists)
                return Result.Failure(
                    "Phone already exists.");

            var position =
                await _positionQueries.GetByIdAsync(
                    vacancy.PositionId,
                    cancellationToken);

            if (position is null)
                return Result.Failure(
                    "Position not found.");

            switch (position.AssignmentType)
            {
                case PositionAssignmentType
                    .SinglePerDepartment:

                    var existsInDepartment =
                        await _positionQueries
                            .PositionAlreadyAssignedInDepartmentAsync(
                                position.Id,
                                vacancy.DepartmentId,
                                0,
                                cancellationToken);

                    if (existsInDepartment)
                    {
                        return Result.Failure(
                            "This position is already " +
                            "assigned to another employee " +
                            "in the same department.");
                    }

                    break;

                case PositionAssignmentType
                    .SingleCompanyWide:

                    var existsCompanyWide =
                        await _positionQueries
                            .PositionAlreadyAssignedCompanyWideAsync(
                                position.Id,
                                0,
                                cancellationToken);

                    if (existsCompanyWide)
                    {
                        return Result.Failure(
                            "This position is already " +
                            "assigned to another employee.");
                    }

                    break;
            }

            var oldStatus = application.Status;

            HireOutcome outcome;

            try
            {
                outcome =
                    await _positionLock.ExecuteAsync(
                    vacancy.PositionId,
                    null,
                    async scope =>
                    {
                        if (!scope.HasPosition)
                        {
                            throw new InvalidOperationException(
                                "Position not found.");
                        }

                        switch (scope
                            .AssignmentType!.Value)
                        {
                            case PositionAssignmentType
                                .SinglePerDepartment:

                                var lockedExistsInDepartment =
                                    await _positionQueries
                                        .PositionAlreadyAssignedInDepartmentAsync(
                                            scope.PositionId,
                                            vacancy.DepartmentId,
                                            0,
                                            cancellationToken);

                                if (lockedExistsInDepartment)
                                {
                                    throw new InvalidOperationException(
                                        "This position is already " +
                                        "assigned to another employee " +
                                        "in the same department.");
                                }

                                break;

                            case PositionAssignmentType
                                .SingleCompanyWide:

                                var lockedExistsCompanyWide =
                                    await _positionQueries
                                        .PositionAlreadyAssignedCompanyWideAsync(
                                            scope.PositionId,
                                            0,
                                            cancellationToken);

                                if (lockedExistsCompanyWide)
                                {
                                    throw new InvalidOperationException(
                                        "This position is already " +
                                        "assigned to another employee.");
                                }

                                break;
                        }

                        var freshStatus =
                            await _context.JobApplications
                                .Where(x =>
                                    x.Id ==
                                        jobApplicationId)
                                .Select(x => x.Status)
                                .FirstOrDefaultAsync(
                                    cancellationToken);

                        if (freshStatus !=
                            ApplicationStatus.Offer)
                        {
                            throw new InvalidOperationException(
                                "Only applications with an " +
                                "accepted offer can be hired.");
                        }

                        var lockedHiredCount =
                            await _context.JobApplications
                                .CountAsync(
                                    x =>
                                        x.JobVacancyId ==
                                            vacancy.Id &&
                                        x.Status ==
                                            ApplicationStatus
                                                .Hired,
                                    cancellationToken);

                        if (lockedHiredCount >=
                            vacancy.NumberOfOpenings)
                        {
                            throw new InvalidOperationException(
                                "No available openings remain " +
                                "for this vacancy.");
                        }

                        string effectiveUserId;
                        string? newUserName = null;

                        if (string.IsNullOrWhiteSpace(
                                candidate.UserId))
                        {
                            var userResult =
                                await _authService
                                    .CreateEmployeeUserAsync(
                                        new CreateEmployeeUserDto
                                        {
                                            FullName =
                                                candidate
                                                    .FullName,
                                            Email =
                                                candidate
                                                    .Email
                                        });

                            if (!userResult.Success ||
                                userResult.Data is null)
                            {
                                throw new InvalidOperationException(
                                    string.IsNullOrWhiteSpace(
                                        userResult.Message)
                                        ? "Failed to create " +
                                          "employee user."
                                        : userResult.Message);
                            }

                            effectiveUserId =
                                userResult.Data.UserId;
                            newUserName =
                                userResult.Data.UserName;
                            createdUserId =
                                userResult.Data.UserId;
                        }
                        else
                        {
                            var userExists =
                                await _context.Users
                                    .AnyAsync(
                                        x =>
                                            x.Id ==
                                                candidate
                                                    .UserId,
                                        cancellationToken);

                            if (!userExists)
                            {
                                throw new InvalidOperationException(
                                    "Candidate user account " +
                                    "not found.");
                            }

                            effectiveUserId =
                                candidate.UserId;
                        }

                        var employee = new Employee
                        {
                            UserId = effectiveUserId,
                            DepartmentId =
                                vacancy.DepartmentId,
                            PositionId =
                                vacancy.PositionId,
                            HireDate = offer.StartDate,
                            Salary = offer.Salary,
                            Status = EmployeeStatus.Active,
                            Phone = phone
                        };

                        _context.Employees.Add(employee);

                        var employeeGroup =
                            await _context.PermissionGroups
                                .FirstOrDefaultAsync(
                                    x => x.Key == "Employee",
                                    cancellationToken);

                        if (employeeGroup is null)
                        {
                            throw new InvalidOperationException(
                                "Employee permission group " +
                                "not found.");
                        }

                        var assignmentExists =
                            await _context
                                .UserPermissionAssignments
                                .AnyAsync(
                                    x =>
                                        x.UserId ==
                                            effectiveUserId &&
                                        x.PermissionGroupId ==
                                            employeeGroup.Id,
                                    cancellationToken);

                        if (!assignmentExists)
                        {
                            _context
                                .UserPermissionAssignments
                                .Add(
                                    new UserPermissionAssignment
                                    {
                                        UserId =
                                            effectiveUserId,
                                        PermissionGroupId =
                                            employeeGroup.Id
                                    });
                        }

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        await _leaveBalanceGenerator
                            .GenerateForEmployeeAsync(
                                employee.Id,
                                DateTime.UtcNow.Year,
                                cancellationToken);

                        candidate.UserId = effectiveUserId;

                        application.HiredEmployeeId =
                            employee.Id;
                        application.HiredOn =
                            DateTime.UtcNow;
                        application.HireSalary =
                            offer.Salary;
                        application.Status =
                            ApplicationStatus.Hired;

                        _context.ApplicationHistories.Add(
                            new ApplicationHistory
                            {
                                JobApplicationId =
                                    application.Id,
                                Action =
                                    ApplicationHistoryAction
                                        .Hired,
                                FromStatus = oldStatus,
                                ToStatus =
                                    ApplicationStatus.Hired,
                                Comment = null,
                                ActorUserId = userId
                            });

                        var activeStatuses = new[]
                        {
                            ApplicationStatus.Submitted,
                            ApplicationStatus.Screening,
                            ApplicationStatus.Interviewing,
                            ApplicationStatus.Offer
                        };

                        var otherApplications =
                            await _context.JobApplications
                                .Where(x =>
                                    x.CandidateId ==
                                        candidate.Id &&
                                    x.Id != application.Id &&
                                    activeStatuses
                                        .Contains(
                                            x.Status))
                                .ToListAsync(
                                    cancellationToken);

                        foreach (var other in
                            otherApplications)
                        {
                            var fromStatus = other.Status;

                            other.Status =
                                ApplicationStatus.Cancelled;

                            _context.ApplicationHistories
                                .Add(
                                    new ApplicationHistory
                                    {
                                        JobApplicationId =
                                            other.Id,
                                        Action =
                                            ApplicationHistoryAction
                                                .StatusChanged,
                                        FromStatus =
                                            fromStatus,
                                        ToStatus =
                                            ApplicationStatus
                                                .Cancelled,
                                        Comment =
                                            "Cancelled " +
                                            "because the " +
                                            "candidate was " +
                                            "hired for " +
                                            "another " +
                                            "application.",
                                        ActorUserId = userId
                                    });
                        }

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        var newHiredCount =
                            await _context.JobApplications
                                .CountAsync(
                                    x =>
                                        x.JobVacancyId ==
                                            vacancy.Id &&
                                        x.Status ==
                                            ApplicationStatus
                                                .Hired,
                                    cancellationToken);

                        if (newHiredCount >=
                                vacancy.NumberOfOpenings &&
                            vacancy.Status !=
                                VacancyStatus.Closed &&
                            vacancy.Status !=
                                VacancyStatus.Cancelled)
                        {
                            try
                            {
                                var closeResult =
                                    await _jobVacancyService
                                        .CloseAsync(
                                            vacancy.Id,
                                            cancellationToken);

                                if (!closeResult.Success)
                                {
                                    Console.WriteLine(
                                        closeResult.Message);
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine(ex.Message);
                            }
                        }

                        return new HireOutcome
                        {
                            EmployeeId = employee.Id,
                            UserId = effectiveUserId,
                            UserName = newUserName,
                            CreatedNewUser =
                                newUserName is not null
                        };
                    },
                    cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                await TryDeleteCreatedUserAsync(
                    createdUserId);

                return Result.Failure(ex.Message);
            }
            catch (Exception ex) when (
                IsSqlTriggerRejection(
                    ex, HiringCapacityTriggerErrorNumber))
            {
                await TryDeleteCreatedUserAsync(
                    createdUserId);

                _logger.LogWarning(
                    ex,
                    "Hiring capacity trigger rejected hire " +
                    "(SqlError {ErrorNumber}). " +
                    "JobApplicationId={JobApplicationId}, " +
                    "JobVacancyId={JobVacancyId}, " +
                    "UserId={UserId}",
                    HiringCapacityTriggerErrorNumber,
                    jobApplicationId,
                    vacancyId,
                    _currentUser.UserId);

                return Result.Failure(
                    HiringCapacityExceededMessage);
            }
            catch (Exception)
            {
                await TryDeleteCreatedUserAsync(
                    createdUserId);

                return Result.Failure(
                    "An unexpected error occurred.");
            }

            try
            {
                await _auditService.LogAsync(
                    RecruitmentAuditActions.Hire,
                    nameof(JobApplication),
                    application.Id.ToString(),
                    new { Status = oldStatus },
                    new
                    {
                        application.Status,
                        application.HiredEmployeeId,
                        application.HiredOn,
                        application.HireSalary
                    },
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Create,
                    nameof(Employee),
                    outcome.EmployeeId.ToString(),
                    null,
                    new
                    {
                        outcome.UserId,
                        outcome.EmployeeId
                    },
                    cancellationToken);

                await NotifyAsync(
                    application,
                    outcome,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }

            return Result.Succeeded(
                "Candidate hired successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    private async Task NotifyAsync(
        JobApplication application,
        HireOutcome outcome,
        CancellationToken cancellationToken)
    {
        try
        {
            if (outcome.CreatedNewUser &&
                !string.IsNullOrWhiteSpace(outcome.UserName))
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = outcome.UserId,
                        Title = "Welcome to MicroERP",
                        Message =
                            "Welcome to MicroERP. Your " +
                            "employee account has been " +
                            "created.",
                        Type = NotificationType.Info,
                        Priority =
                            NotificationPriority.Normal,
                        Module = "Recruitment",
                        EntityType = nameof(Employee),
                        EntityId = outcome.EmployeeId
                    },
                    cancellationToken);

                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = outcome.UserId,
                        Title = "Account Created",
                        Message =
                            $"Your MicroERP account has " +
                            $"been created. Username: " +
                            $"{outcome.UserName}. Please " +
                            $"change your initial password " +
                            $"after your first login.",
                        Type = NotificationType.Warning,
                        Priority =
                            NotificationPriority.High,
                        Module = "Recruitment",
                        EntityType = nameof(Employee),
                        EntityId = outcome.EmployeeId
                    },
                    cancellationToken);
            }

            var candidate = application.Candidate;
            var vacancy = application.JobVacancy;

            if (candidate is null || vacancy is null)
                return;

            var employeeIds =
                new[]
                {
                    vacancy.HiringManagerEmployeeId,
                    vacancy.RecruiterEmployeeId
                }
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .Distinct()
                .ToList();

            if (employeeIds.Count > 0)
            {
                var teamUserIds =
                    await _context.Employees
                        .AsNoTracking()
                        .Where(x =>
                            employeeIds.Contains(x.Id) &&
                            x.UserId != null)
                        .Select(x => x.UserId)
                        .Distinct()
                        .ToListAsync(cancellationToken);

                foreach (var teamUserId in teamUserIds)
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId = teamUserId!,
                            Title = "Candidate Hired",
                            Message =
                                $"'{candidate.FullName}' has " +
                                $"been hired for the vacancy " +
                                $"'{vacancy.TitleEn}'.",
                            Type = NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module = "Recruitment",
                            EntityType =
                                nameof(JobApplication),
                            EntityId = application.Id
                        },
                        cancellationToken);
                }
            }

            var department =
                await _context.Departments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x =>
                            x.Id == vacancy.DepartmentId,
                        cancellationToken);

            if (department?.ManagerEmployeeId is
                    int managerId &&
                managerId != outcome.EmployeeId)
            {
                var managerEmployee =
                    await _employeeQueries.GetByIdAsync(
                        managerId);

                if (managerEmployee is not null &&
                    !string.IsNullOrWhiteSpace(
                        managerEmployee.UserId))
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                managerEmployee.UserId,
                            Title = "New Employee Added",
                            Message =
                                $"A new employee, " +
                                $"{candidate.FullName}, " +
                                $"has been added to your " +
                                $"department " +
                                $"({department.NameEn}).",
                            Type = NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module = "Employee",
                            EntityType = "Employee",
                            EntityId = outcome.EmployeeId
                        },
                        cancellationToken);
                }
            }
        }
        catch
        {
        }
    }

    private async Task TryDeleteCreatedUserAsync(
        string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return;

        try
        {
            await _authService.DeleteUserAsync(userId);
        }
        catch
        {
        }
    }

    private sealed class HireOutcome
    {
        public int EmployeeId { get; set; }

        public string UserId { get; set; } = null!;

        public string? UserName { get; set; }

        public bool CreatedNewUser { get; set; }
    }
}
