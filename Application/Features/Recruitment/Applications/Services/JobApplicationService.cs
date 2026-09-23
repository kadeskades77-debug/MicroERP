using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;
using MicroERP.Application.Features.Recruitment.Applications.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.Applications.Services;

public class JobApplicationService : IJobApplicationService
{
    private readonly IApplicationDbContext _context;
    private readonly IJobApplicationQueries _jobApplicationQueries;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public JobApplicationService(
        IApplicationDbContext context,
        IJobApplicationQueries jobApplicationQueries,
        IAuditService auditService,
        INotificationService notificationService,
        ICurrentUserService currentUser)
    {
        _context = context;
        _jobApplicationQueries = jobApplicationQueries;
        _auditService = auditService;
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    // =========================================================
    // Create
    // =========================================================

    public async Task<Result<JobApplicationDto>> CreateAsync(
        CreateJobApplicationDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result<JobApplicationDto>.Failure(
                    "User not authenticated.");
            }

            if (dto.JobVacancyId <= 0)
            {
                return Result<JobApplicationDto>.Failure(
                    "Invalid job vacancy ID.");
            }

            if (dto.CandidateId <= 0)
            {
                return Result<JobApplicationDto>.Failure(
                    "Invalid candidate ID.");
            }

            var vacancy =
                await _jobApplicationQueries.GetVacancyAsync(
                    dto.JobVacancyId,
                    cancellationToken);

            if (vacancy is null)
            {
                return Result<JobApplicationDto>.Failure(
                    "Job vacancy not found.");
            }

            if (vacancy.Status != VacancyStatus.Published)
            {
                return Result<JobApplicationDto>.Failure(
                    "Job vacancy is not open for applications.");
            }

            if (vacancy.ExpiresOn.HasValue &&
                vacancy.ExpiresOn.Value <= DateTime.UtcNow)
            {
                return Result<JobApplicationDto>.Failure(
                    "Job vacancy has expired.");
            }

            var candidate =
                await _jobApplicationQueries.GetCandidateAsync(
                    dto.CandidateId,
                    cancellationToken);

            if (candidate is null)
            {
                return Result<JobApplicationDto>.Failure(
                    "Candidate not found.");
            }

            if (await _jobApplicationQueries.ApplicationExistsAsync(
                    dto.JobVacancyId,
                    dto.CandidateId,
                    cancellationToken))
            {
                return Result<JobApplicationDto>.Failure(
                    "An application for this candidate " +
                    "already exists for this job vacancy.");
            }

            var application = new JobApplication
            {
                JobVacancyId = vacancy.Id,
                CandidateId = candidate.Id,
                Status = ApplicationStatus.Submitted,
                AppliedOn = DateTime.UtcNow,
                CoverLetter = NormalizeOptional(dto.CoverLetter)
            };

            _context.JobApplications.Add(application);

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplication = application,
                    Action = ApplicationHistoryAction.Created,
                    FromStatus = null,
                    ToStatus = ApplicationStatus.Submitted,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(JobApplication),
                application.Id.ToString(),
                null,
                new
                {
                    application.JobVacancyId,
                    application.CandidateId,
                    application.Status,
                    application.AppliedOn,
                    application.CoverLetter,
                    application.IsActive
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                vacancy,
                application,
                "New Job Application Received",
                "A new application has been submitted for " +
                $"'{vacancy.TitleEn}'.",
                cancellationToken);

            return Result<JobApplicationDto>.Succeeded(
                ToDto(application, vacancy, candidate),
                "Application submitted successfully.");
        }
        catch (Exception)
        {
            return Result<JobApplicationDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Get By Id
    // =========================================================

    public async Task<Result<JobApplicationDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
            {
                return Result<JobApplicationDto>.Failure(
                    "Job application not found.");
            }

            return Result<JobApplicationDto>.Succeeded(
                ToDto(
                    application,
                    application.JobVacancy,
                    application.Candidate));
        }
        catch (Exception)
        {
            return Result<JobApplicationDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    public async Task<
        Result<PagedResult<JobApplicationListDto>>> GetAllAsync(
        string? search,
        int? vacancyId,
        int? candidateId,
        ApplicationStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _jobApplicationQueries.GetPagedAsync(
                    search,
                    vacancyId,
                    candidateId,
                    status,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<JobApplicationListDto>>
                .Succeeded(
                    new PagedResult<JobApplicationListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<JobApplicationListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    // =========================================================
    // Update
    // =========================================================

    public async Task<Result> UpdateAsync(
        int id,
        UpdateJobApplicationDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (IsTerminal(application.Status))
            {
                return Result.Failure(
                    "Cannot update an application " +
                    "that has already concluded.");
            }

            var oldCoverLetter = application.CoverLetter;

            if (dto.CoverLetter is not null)
            {
                application.CoverLetter =
                    NormalizeOptional(dto.CoverLetter);
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(JobApplication),
                application.Id.ToString(),
                new { CoverLetter = oldCoverLetter },
                new { application.CoverLetter },
                cancellationToken);

            return Result.Succeeded(
                "Application updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Start Screening
    // =========================================================

    public async Task<Result> StartScreeningAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (application.Status !=
                ApplicationStatus.Submitted)
            {
                return Result.Failure(
                    IsValidTransition(
                        application.Status,
                        ApplicationStatus.Screening)
                        ? "Screening can only be started " +
                          "from a submitted application."
                        : InvalidTransitionMessage(
                            application.Status,
                            ApplicationStatus.Screening));
            }

            var oldStatus = application.Status;

            application.Status = ApplicationStatus.Screening;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = oldStatus,
                    ToStatus = ApplicationStatus.Screening,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.StartScreening,
                nameof(JobApplication),
                application.Id.ToString(),
                new { Status = oldStatus },
                new { application.Status },
                cancellationToken);

            return Result.Succeeded(
                "Application moved to screening.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Screening Passed
    // =========================================================

    public async Task<Result> PassScreeningAsync(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (application.Status !=
                ApplicationStatus.Screening)
            {
                return Result.Failure(
                    IsValidTransition(
                        application.Status,
                        ApplicationStatus.Interviewing)
                        ? "Screening pass requires the " +
                          "application to be in Screening status."
                        : InvalidTransitionMessage(
                            application.Status,
                            ApplicationStatus.Interviewing));
            }

            var oldStatus = application.Status;
            var notes = NormalizeOptional(dto.ScreeningNotes);

            application.ScreeningResult =
                ScreeningResult.Passed;

            if (dto.ScreeningNotes is not null)
                application.ScreeningNotes = notes;

            application.ScreenedByUserId = userId;
            application.ScreenedOn = DateTime.UtcNow;
            application.Status =
                ApplicationStatus.Interviewing;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action = ApplicationHistoryAction
                        .ScreeningPassed,
                    FromStatus = oldStatus,
                    ToStatus =
                        ApplicationStatus.Interviewing,
                    Comment = notes,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.PassScreening,
                nameof(JobApplication),
                application.Id.ToString(),
                new
                {
                    application.Status,
                    application.ScreeningResult
                },
                new
                {
                    application.Status,
                    application.ScreeningResult,
                    application.ScreenedByUserId,
                    application.ScreenedOn
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                application.JobVacancy,
                application,
                "Application Passed Screening",
                $"The application for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has passed screening.",
                cancellationToken);

            return Result.Succeeded(
                "Application passed screening.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Screening On Hold
    // =========================================================

    public async Task<Result> OnHoldScreeningAsync(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (application.Status !=
                ApplicationStatus.Screening)
            {
                return Result.Failure(
                    "Screening on hold requires the " +
                    "application to be in Screening status.");
            }

            var notes = NormalizeOptional(dto.ScreeningNotes);

            application.ScreeningResult =
                ScreeningResult.OnHold;

            if (dto.ScreeningNotes is not null)
                application.ScreeningNotes = notes;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = ApplicationStatus.Screening,
                    ToStatus = ApplicationStatus.Screening,
                    Comment = notes ??
                              "Screening placed on hold.",
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.OnHoldScreening,
                nameof(JobApplication),
                application.Id.ToString(),
                new { application.ScreeningResult },
                new
                {
                    application.ScreeningResult,
                    application.ScreeningNotes
                },
                cancellationToken);

            return Result.Succeeded(
                "Application screening placed on hold.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Return To Submitted
    // =========================================================

    public async Task<Result> ReturnToSubmittedAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (!IsValidTransition(
                    application.Status,
                    ApplicationStatus.Submitted))
            {
                return Result.Failure(
                    InvalidTransitionMessage(
                        application.Status,
                        ApplicationStatus.Submitted));
            }

            var oldStatus = application.Status;

            application.Status = ApplicationStatus.Submitted;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = oldStatus,
                    ToStatus = ApplicationStatus.Submitted,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.ReturnToSubmitted,
                nameof(JobApplication),
                application.Id.ToString(),
                new { Status = oldStatus },
                new { application.Status },
                cancellationToken);

            return Result.Succeeded(
                "Application returned to submitted.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Reject
    // =========================================================

    public async Task<Result> RejectAsync(
        int id,
        RejectJobApplicationDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var reason = NormalizeOptional(dto.Reason);

            if (reason is null)
            {
                return Result.Failure(
                    "Rejection reason is required.");
            }

            if (reason.Length > 2000)
            {
                return Result.Failure(
                    "Rejection reason cannot exceed " +
                    "2000 characters.");
            }

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (!IsValidTransition(
                    application.Status,
                    ApplicationStatus.Rejected))
            {
                return Result.Failure(
                    InvalidTransitionMessage(
                        application.Status,
                        ApplicationStatus.Rejected));
            }

            var oldStatus = application.Status;
            var screeningNotes =
                NormalizeOptional(dto.ScreeningNotes);

            application.RejectionReason = reason;
            application.RejectedByUserId = userId;
            application.RejectedOn = DateTime.UtcNow;
            application.Status = ApplicationStatus.Rejected;

            if (oldStatus == ApplicationStatus.Screening)
            {
                application.ScreeningResult =
                    ScreeningResult.Rejected;

                application.ScreenedByUserId ??= userId;
                application.ScreenedOn ??= DateTime.UtcNow;

                if (dto.ScreeningNotes is not null)
                    application.ScreeningNotes = screeningNotes;
            }

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        oldStatus == ApplicationStatus.Screening
                            ? ApplicationHistoryAction
                                .ScreeningRejected
                            : ApplicationHistoryAction.Rejected,
                    FromStatus = oldStatus,
                    ToStatus = ApplicationStatus.Rejected,
                    Comment = reason,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Reject,
                nameof(JobApplication),
                application.Id.ToString(),
                new
                {
                    application.Status,
                    application.RejectionReason
                },
                new
                {
                    application.Status,
                    application.RejectionReason,
                    application.RejectedByUserId,
                    application.RejectedOn,
                    application.ScreeningResult
                },
                cancellationToken);

            await NotifyCandidateAsync(
                application,
                application.Candidate,
                oldStatus == ApplicationStatus.Screening
                    ? "Application Rejected at Screening"
                    : "Application Rejected",
                oldStatus == ApplicationStatus.Screening
                    ? $"Your application has been rejected " +
                      $"during screening. Reason: {reason}"
                    : $"Your application has been rejected. " +
                      $"Reason: {reason}",
                cancellationToken);

            return Result.Succeeded(
                "Application rejected.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Withdraw
    // =========================================================

    public async Task<Result> WithdrawAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (IsTerminal(application.Status))
            {
                return Result.Failure(
                    "Cannot withdraw an application that " +
                    $"is already {application.Status}.");
            }

            var oldStatus = application.Status;

            application.Status = ApplicationStatus.Withdrawn;
            application.WithdrawnOn = DateTime.UtcNow;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action = ApplicationHistoryAction.Withdrawn,
                    FromStatus = oldStatus,
                    ToStatus = ApplicationStatus.Withdrawn,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.Withdraw,
                nameof(JobApplication),
                application.Id.ToString(),
                new { Status = oldStatus },
                new
                {
                    application.Status,
                    application.WithdrawnOn
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                application.JobVacancy,
                application,
                "Application Withdrawn",
                $"An application for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been withdrawn.",
                cancellationToken);

            return Result.Succeeded(
                "Application withdrawn.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Change Status
    // =========================================================

    public async Task<Result> ChangeStatusAsync(
        int id,
        ChangeStatusDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            if (!Enum.IsDefined(dto.NewStatus))
            {
                return Result.Failure(
                    "Invalid application status.");
            }

            var application =
                await _jobApplicationQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (application is null)
                return Result.Failure(
                    "Job application not found.");

            if (!IsValidTransition(
                    application.Status,
                dto.NewStatus))
            {
                return Result.Failure(
                    InvalidTransitionMessage(
                        application.Status,
                        dto.NewStatus));
            }

            if (dto.NewStatus == ApplicationStatus.Rejected)
            {
                return Result.Failure(
                    "Use the reject operation to reject " +
                    "an application.");
            }

            if (dto.NewStatus == ApplicationStatus.Withdrawn)
            {
                return Result.Failure(
                    "Use the withdraw operation to withdraw " +
                    "an application.");
            }

            if (application.Status ==
                    ApplicationStatus.Screening &&
                dto.NewStatus ==
                    ApplicationStatus.Interviewing)
            {
                return Result.Failure(
                    "Screening must be passed before " +
                    "moving to Interviewing.");
            }

            if (dto.NewStatus == ApplicationStatus.Offer ||
                dto.NewStatus == ApplicationStatus.Hired)
            {
                return Result.Failure(
                    $"Transition to {dto.NewStatus} " +
                    "is not supported.");
            }

            if (application.Status == ApplicationStatus.Offer)
            {
                return Result.Failure(
                    "Transitions from Offer are not " +
                    "supported.");
            }

            var oldStatus = application.Status;

            application.Status = dto.NewStatus;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = oldStatus,
                    ToStatus = dto.NewStatus,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.ChangeStatus,
                nameof(JobApplication),
                application.Id.ToString(),
                new { Status = oldStatus },
                new { application.Status },
                cancellationToken);

            return Result.Succeeded(
                "Application status updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static bool IsTerminal(ApplicationStatus status)
    {
        return status is
            ApplicationStatus.Hired or
            ApplicationStatus.Rejected or
            ApplicationStatus.Withdrawn or
            ApplicationStatus.Cancelled;
    }

    private static bool IsValidTransition(
        ApplicationStatus from,
        ApplicationStatus to)
    {
        return (from, to) switch
        {
            (ApplicationStatus.Submitted,
                ApplicationStatus.Screening)
                => true,
            (ApplicationStatus.Submitted,
                ApplicationStatus.Cancelled)
                => true,
            (ApplicationStatus.Screening,
                ApplicationStatus.Interviewing)
                => true,
            (ApplicationStatus.Screening,
                ApplicationStatus.Rejected)
                => true,
            (ApplicationStatus.Screening,
                ApplicationStatus.Submitted)
                => true,
            (ApplicationStatus.Screening,
                ApplicationStatus.Withdrawn)
                => true,
            (ApplicationStatus.Interviewing,
                ApplicationStatus.Offer)
                => true,
            (ApplicationStatus.Interviewing,
                ApplicationStatus.Rejected)
                => true,
            (ApplicationStatus.Interviewing,
                ApplicationStatus.Withdrawn)
                => true,
            (ApplicationStatus.Interviewing,
                ApplicationStatus.Screening)
                => true,
            (ApplicationStatus.Offer,
                ApplicationStatus.Rejected)
                => true,
            (ApplicationStatus.Offer,
                ApplicationStatus.Interviewing)
                => true,
            (ApplicationStatus.Offer,
                ApplicationStatus.Withdrawn)
                => true,
            _ => false
        };
    }

    private static string InvalidTransitionMessage(
        ApplicationStatus from,
        ApplicationStatus to)
    {
        return $"Invalid status transition from " +
               $"{from} to {to}.";
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private async Task NotifyVacancyTeamAsync(
        JobVacancy? vacancy,
        JobApplication application,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            if (vacancy is null)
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

            if (employeeIds.Count == 0)
                return;

            var userIds =
                await _context.Employees
                    .AsNoTracking()
                    .Where(x =>
                        employeeIds.Contains(x.Id) &&
                        x.UserId != null)
                    .Select(x => x.UserId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

            foreach (var userId in userIds)
            {
                await _notificationService.CreateAsync(
                    new CreateNotificationDto
                    {
                        RecipientUserId = userId!,
                        Title = title,
                        Message = message,
                        Type = NotificationType.Info,
                        Priority =
                            NotificationPriority.Normal,
                        Module = "Recruitment",
                        EntityType = nameof(JobApplication),
                        EntityId = application.Id
                    },
                    cancellationToken);
            }
        }
        catch
        {
            // Notification failure must not
            // affect the business operation.
        }
    }

    private async Task NotifyCandidateAsync(
        JobApplication application,
        Candidate? candidate,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            if (candidate is null ||
                string.IsNullOrWhiteSpace(candidate.UserId))
            {
                return;
            }

            await _notificationService.CreateAsync(
                new CreateNotificationDto
                {
                    RecipientUserId = candidate.UserId,
                    Title = title,
                    Message = message,
                    Type = NotificationType.Info,
                    Priority = NotificationPriority.Normal,
                    Module = "Recruitment",
                    EntityType = nameof(JobApplication),
                    EntityId = application.Id
                },
                cancellationToken);
        }
        catch
        {
            // Notification failure must not
            // affect the business operation.
        }
    }

    private static JobApplicationDto ToDto(
        JobApplication application,
        JobVacancy? vacancy,
        Candidate? candidate)
    {
        return new JobApplicationDto
        {
            Id = application.Id,
            JobVacancyId = application.JobVacancyId,
            VacancyTitle = vacancy?.TitleEn,
            CandidateId = application.CandidateId,
            CandidateName = candidate?.FullName,
            Status = application.Status,
            AppliedOn = application.AppliedOn,
            CoverLetter = application.CoverLetter,
            ScreeningResult = application.ScreeningResult,
            ScreeningNotes = application.ScreeningNotes,
            ScreenedByUserId = application.ScreenedByUserId,
            ScreenedOn = application.ScreenedOn,
            RejectionReason = application.RejectionReason,
            RejectedByUserId = application.RejectedByUserId,
            RejectedOn = application.RejectedOn,
            WithdrawnOn = application.WithdrawnOn,
            IsActive = application.IsActive
        };
    }

    private static JobApplicationListDto ToListDto(
        JobApplication application)
    {
        return new JobApplicationListDto
        {
            Id = application.Id,
            JobVacancyId = application.JobVacancyId,
            VacancyTitle = application.JobVacancy?.TitleEn,
            CandidateId = application.CandidateId,
            CandidateName = application.Candidate?.FullName,
            Status = application.Status,
            ScreeningResult = application.ScreeningResult,
            AppliedOn = application.AppliedOn,
            IsActive = application.IsActive
        };
    }
}
