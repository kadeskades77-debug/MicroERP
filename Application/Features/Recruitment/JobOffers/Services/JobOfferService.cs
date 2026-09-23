using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;
using MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Services;

public class JobOfferService : IJobOfferService
{
    private readonly IApplicationDbContext _context;
    private readonly IJobOfferQueries _jobOfferQueries;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public JobOfferService(
        IApplicationDbContext context,
        IJobOfferQueries jobOfferQueries,
        IAuditService auditService,
        INotificationService notificationService,
        ICurrentUserService currentUser)
    {
        _context = context;
        _jobOfferQueries = jobOfferQueries;
        _auditService = auditService;
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    // =========================================================
    // Create
    // =========================================================

    public async Task<Result<JobOfferDto>> CreateAsync(
        CreateJobOfferDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            dto.StartDate = NormalizeUtc(dto.StartDate);
            dto.ExpiryDate = NormalizeUtc(dto.ExpiryDate);

            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result<JobOfferDto>.Failure(
                    "User not authenticated.");
            }

            if (dto.JobApplicationId <= 0)
            {
                return Result<JobOfferDto>.Failure(
                    "Invalid job application ID.");
            }

            var dateError =
                ValidateOfferData(
                    dto.Salary,
                    dto.StartDate,
                    dto.ExpiryDate);

            if (dateError is not null)
            {
                return Result<JobOfferDto>.Failure(dateError);
            }

            var application =
                await _jobOfferQueries.GetApplicationAsync(
                    dto.JobApplicationId,
                    cancellationToken);

            if (application is null)
            {
                return Result<JobOfferDto>.Failure(
                    "Job application not found.");
            }

            if (IsTerminal(application.Status))
            {
                return Result<JobOfferDto>.Failure(
                    "Cannot create an offer for an application " +
                    "that has already concluded.");
            }

            if (application.Status !=
                ApplicationStatus.Interviewing)
            {
                return Result<JobOfferDto>.Failure(
                    "Offers can only be created for " +
                    "applications in Interviewing status.");
            }

            var recommendation =
                await _jobOfferQueries
                    .GetLatestRecommendationAsync(
                        dto.JobApplicationId,
                        cancellationToken);

            if (recommendation is null)
            {
                return Result<JobOfferDto>.Failure(
                    "No completed interview evaluation found " +
                    "for this application.");
            }

            if (recommendation is not
                (InterviewRecommendation.Hire or
                 InterviewRecommendation.StrongHire))
            {
                return Result<JobOfferDto>.Failure(
                    "Latest interview recommendation does not " +
                    "allow creating an offer.");
            }

            if (await _jobOfferQueries.HasActiveOfferAsync(
                    dto.JobApplicationId,
                    cancellationToken))
            {
                return Result<JobOfferDto>.Failure(
                    "An active offer already exists for " +
                    "this application.");
            }

            var offer = new JobOffer
            {
                JobApplicationId = application.Id,
                Salary = dto.Salary,
                StartDate = dto.StartDate,
                ExpiryDate = dto.ExpiryDate,
                Benefits = NormalizeOptional(dto.Benefits),
                TermsNotes = NormalizeOptional(dto.TermsNotes),
                Status = OfferStatus.Draft
            };

            _context.JobOffers.Add(offer);

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.OfferCreated,
                    FromStatus = application.Status,
                    ToStatus = application.Status,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(JobOffer),
                offer.Id.ToString(),
                null,
                new
                {
                    offer.JobApplicationId,
                    offer.Salary,
                    offer.StartDate,
                    offer.ExpiryDate,
                    offer.Status,
                    offer.IsActive
                },
                cancellationToken);

            return Result<JobOfferDto>.Succeeded(
                ToDto(offer, application),
                "Draft offer created successfully.");
        }
        catch (Exception)
        {
            return Result<JobOfferDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Get By Id
    // =========================================================

    public async Task<Result<JobOfferDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
            {
                return Result<JobOfferDto>.Failure(
                    "Job offer not found.");
            }

            if (IsExpired(offer))
            {
                await ExpireOfferAsync(
                    offer,
                    _currentUser.UserId,
                    cancellationToken);
            }

            return Result<JobOfferDto>.Succeeded(
                ToDto(offer, offer.JobApplication));
        }
        catch (Exception)
        {
            return Result<JobOfferDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    public async Task<
        Result<PagedResult<JobOfferListDto>>> GetAllAsync(
        string? search,
        int? jobApplicationId,
        OfferStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _jobOfferQueries.GetPagedAsync(
                    search,
                    jobApplicationId,
                    status,
                    fromDate,
                    toDate,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<JobOfferListDto>>
                .Succeeded(
                    new PagedResult<JobOfferListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<JobOfferListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    // =========================================================
    // Update
    // =========================================================

    public async Task<Result> UpdateAsync(
        int id,
        UpdateJobOfferDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            dto.StartDate = NormalizeUtc(dto.StartDate);
            dto.ExpiryDate = NormalizeUtc(dto.ExpiryDate);

            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (offer.Status != OfferStatus.Draft)
            {
                return Result.Failure(
                    "Only draft offers can be updated.");
            }

            var dateError =
                ValidateOfferData(
                    dto.Salary,
                    dto.StartDate,
                    dto.ExpiryDate);

            if (dateError is not null)
                return Result.Failure(dateError);

            var old = new
            {
                offer.Salary,
                offer.StartDate,
                offer.ExpiryDate,
                offer.Benefits,
                offer.TermsNotes
            };

            offer.Salary = dto.Salary;
            offer.StartDate = dto.StartDate;
            offer.ExpiryDate = dto.ExpiryDate;

            if (dto.Benefits is not null)
                offer.Benefits = NormalizeOptional(dto.Benefits);

            if (dto.TermsNotes is not null)
                offer.TermsNotes =
                    NormalizeOptional(dto.TermsNotes);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(JobOffer),
                offer.Id.ToString(),
                old,
                new
                {
                    offer.Salary,
                    offer.StartDate,
                    offer.ExpiryDate,
                    offer.Benefits,
                    offer.TermsNotes
                },
                cancellationToken);

            return Result.Succeeded(
                "Offer updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Delete
    // =========================================================

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (offer.Status != OfferStatus.Draft)
            {
                return Result.Failure(
                    "Only draft offers can be deleted.");
            }

            offer.IsDeleted = true;
            offer.IsActive = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(JobOffer),
                offer.Id.ToString(),
                new { offer.Status },
                new
                {
                    offer.Status,
                    offer.IsDeleted,
                    offer.IsActive
                },
                cancellationToken);

            return Result.Succeeded(
                "Offer deleted successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Send
    // =========================================================

    public async Task<Result> SendAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (offer.Status != OfferStatus.Draft)
            {
                return Result.Failure(
                    "Only draft offers can be sent.");
            }

            if (!offer.ExpiryDate.HasValue)
            {
                return Result.Failure(
                    "Offer expiry date is required.");
            }

            var dateError =
                ValidateOfferData(
                    offer.Salary,
                    offer.StartDate,
                    offer.ExpiryDate.Value);

            if (dateError is not null)
                return Result.Failure(dateError);

            var application = offer.JobApplication;

            if (application is null)
            {
                return Result.Failure(
                    "Job application not found.");
            }

            var oldAppStatus = application.Status;

            if (application.Status ==
                ApplicationStatus.Interviewing)
            {
                application.Status = ApplicationStatus.Offer;
            }
            else if (application.Status !=
                     ApplicationStatus.Offer)
            {
                return Result.Failure(
                    "Application is not in a valid state " +
                    "for sending an offer.");
            }

            var oldOfferStatus = offer.Status;

            offer.Status = OfferStatus.Sent;
            offer.SentByUserId = userId;
            offer.SentOn = DateTime.UtcNow;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.OfferSent,
                    FromStatus = oldAppStatus,
                    ToStatus = application.Status,
                    Comment = null,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.SendOffer,
                nameof(JobOffer),
                offer.Id.ToString(),
                new { Status = oldOfferStatus },
                new
                {
                    offer.Status,
                    offer.SentByUserId,
                    offer.SentOn,
                    ApplicationStatus = application.Status
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                offer,
                application,
                "Offer Sent",
                $"An offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been sent to " +
                $"'{application.Candidate?.FullName}'.",
                cancellationToken);

            await NotifyCandidateAsync(
                offer,
                application.Candidate,
                "Job Offer Received",
                $"You have received an offer for " +
                $"'{application.JobVacancy?.TitleEn}'.",
                cancellationToken);

            return Result.Succeeded("Offer sent successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Accept
    // =========================================================

    public async Task<Result> AcceptAsync(
        int id,
        OfferDecisionDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (IsExpired(offer))
            {
                await ExpireOfferAsync(
                    offer,
                    userId,
                    cancellationToken);

                return Result.Failure("Offer has expired.");
            }

            if (offer.Status != OfferStatus.Sent)
            {
                return Result.Failure(
                    "Only sent offers can be accepted.");
            }

            var application = offer.JobApplication;

            if (application is null)
            {
                return Result.Failure(
                    "Job application not found.");
            }

            var notes = NormalizeOptional(dto?.DecisionNotes);
            var oldOfferStatus = offer.Status;

            offer.Status = OfferStatus.Accepted;
            offer.DecisionByUserId = userId;
            offer.DecidedOn = DateTime.UtcNow;
            offer.DecisionNotes = notes;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.OfferAccepted,
                    FromStatus = application.Status,
                    ToStatus = application.Status,
                    Comment = notes,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.AcceptOffer,
                nameof(JobOffer),
                offer.Id.ToString(),
                new { Status = oldOfferStatus },
                new
                {
                    offer.Status,
                    offer.DecisionByUserId,
                    offer.DecidedOn,
                    offer.DecisionNotes
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                offer,
                application,
                "Offer Accepted",
                $"The offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been accepted by " +
                $"'{application.Candidate?.FullName}'.",
                cancellationToken);

            return Result.Succeeded(
                "Offer accepted successfully.");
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
        RejectOfferDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var notes =
                NormalizeOptional(dto?.DecisionNotes);

            if (notes is null)
            {
                return Result.Failure(
                    "Rejection reason is required.");
            }

            if (notes.Length > 2000)
            {
                return Result.Failure(
                    "Rejection reason cannot exceed " +
                    "2000 characters.");
            }

            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (IsExpired(offer))
            {
                await ExpireOfferAsync(
                    offer,
                    userId,
                    cancellationToken);

                return Result.Failure("Offer has expired.");
            }

            if (offer.Status != OfferStatus.Sent)
            {
                return Result.Failure(
                    "Only sent offers can be rejected.");
            }

            var application = offer.JobApplication;

            if (application is null)
            {
                return Result.Failure(
                    "Job application not found.");
            }

            var oldOfferStatus = offer.Status;
            var oldAppStatus = application.Status;

            offer.Status = OfferStatus.Rejected;
            offer.DecisionByUserId = userId;
            offer.DecidedOn = DateTime.UtcNow;
            offer.DecisionNotes = notes;

            if (application.Status ==
                ApplicationStatus.Offer)
            {
                application.Status =
                    ApplicationStatus.Interviewing;
            }

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.OfferRejected,
                    FromStatus = oldAppStatus,
                    ToStatus = application.Status,
                    Comment = notes,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.RejectOffer,
                nameof(JobOffer),
                offer.Id.ToString(),
                new { Status = oldOfferStatus },
                new
                {
                    offer.Status,
                    offer.DecisionByUserId,
                    offer.DecidedOn,
                    offer.DecisionNotes,
                    ApplicationStatus = application.Status
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                offer,
                application,
                "Offer Rejected",
                $"The offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been rejected. Reason: {notes}",
                cancellationToken);

            await NotifyCandidateAsync(
                offer,
                application.Candidate,
                "Offer Rejected",
                $"Your offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been rejected. Reason: {notes}",
                cancellationToken);

            return Result.Succeeded("Offer rejected.");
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
        OfferDecisionDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var userId = _currentUser.UserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Result.Failure("User not authenticated.");

            var offer =
                await _jobOfferQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (offer is null)
                return Result.Failure("Job offer not found.");

            if (IsExpired(offer))
            {
                await ExpireOfferAsync(
                    offer,
                    userId,
                    cancellationToken);

                return Result.Failure("Offer has expired.");
            }

            if (offer.Status != OfferStatus.Sent)
            {
                return Result.Failure(
                    "Only sent offers can be withdrawn.");
            }

            var application = offer.JobApplication;

            if (application is null)
            {
                return Result.Failure(
                    "Job application not found.");
            }

            var notes = NormalizeOptional(dto?.DecisionNotes);
            var oldOfferStatus = offer.Status;
            var oldAppStatus = application.Status;

            offer.Status = OfferStatus.Withdrawn;
            offer.DecisionByUserId = userId;
            offer.DecidedOn = DateTime.UtcNow;
            offer.DecisionNotes = notes;

            if (application.Status ==
                ApplicationStatus.Offer)
            {
                application.Status =
                    ApplicationStatus.Interviewing;
            }

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action = ApplicationHistoryAction
                        .OfferWithdrawn,
                    FromStatus = oldAppStatus,
                    ToStatus = application.Status,
                    Comment = notes,
                    ActorUserId = userId
                });

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.WithdrawOffer,
                nameof(JobOffer),
                offer.Id.ToString(),
                new { Status = oldOfferStatus },
                new
                {
                    offer.Status,
                    offer.DecisionByUserId,
                    offer.DecidedOn,
                    offer.DecisionNotes,
                    ApplicationStatus = application.Status
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                offer,
                application,
                "Offer Withdrawn",
                $"The offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been withdrawn.",
                cancellationToken);

            await NotifyCandidateAsync(
                offer,
                application.Candidate,
                "Offer Withdrawn",
                $"Your offer for " +
                $"'{application.JobVacancy?.TitleEn}' " +
                $"has been withdrawn.",
                cancellationToken);

            return Result.Succeeded("Offer withdrawn.");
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

    private static bool IsTerminal(
        ApplicationStatus status)
    {
        return status is
            ApplicationStatus.Hired or
            ApplicationStatus.Rejected or
            ApplicationStatus.Withdrawn or
            ApplicationStatus.Cancelled;
    }

    private static bool IsExpired(JobOffer offer)
    {
        return offer.Status == OfferStatus.Sent &&
               offer.ExpiryDate.HasValue &&
               offer.ExpiryDate.Value.Date <
                   DateTime.UtcNow.Date;
    }

    private static string? ValidateOfferData(
        decimal salary,
        DateTime startDate,
        DateTime expiryDate)
    {
        if (salary <= 0)
            return "Salary must be greater than zero.";

        if (startDate.Date < DateTime.UtcNow.Date)
            return "Start date must be today or later.";

        if (expiryDate.Date < DateTime.UtcNow.Date)
            return "Expiry date must be today or later.";

        if (expiryDate.Date < startDate.Date)
            return "Expiry date cannot be before start date.";

        return null;
    }

    private async Task ExpireOfferAsync(
        JobOffer offer,
        string? userId,
        CancellationToken cancellationToken)
    {
        offer.Status = OfferStatus.Expired;
        offer.DecisionByUserId = null;
        offer.DecidedOn = DateTime.UtcNow;
        offer.DecisionNotes = "Offer expired.";

        var application = offer.JobApplication;

        if (application is not null &&
            application.Status == ApplicationStatus.Offer)
        {
            application.Status =
                ApplicationStatus.Interviewing;

            _context.ApplicationHistories.Add(
                new ApplicationHistory
                {
                    JobApplicationId = application.Id,
                    Action =
                        ApplicationHistoryAction.StatusChanged,
                    FromStatus = ApplicationStatus.Offer,
                    ToStatus =
                        ApplicationStatus.Interviewing,
                    Comment = "Offer expired.",
                    ActorUserId = userId
                });
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            RecruitmentAuditActions.ExpireOffer,
            nameof(JobOffer),
            offer.Id.ToString(),
            new { Status = OfferStatus.Sent },
            new
            {
                offer.Status,
                offer.DecidedOn,
                offer.DecisionNotes,
                ApplicationStatus = application?.Status
            },
            cancellationToken);
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };
    }

    private static DateTime? NormalizeUtc(DateTime? value)
    {
        return value.HasValue
            ? NormalizeUtc(value.Value)
            : null;
    }

    private async Task NotifyVacancyTeamAsync(
        JobOffer offer,
        JobApplication application,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            var vacancy = application.JobVacancy;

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
                        EntityType = nameof(JobOffer),
                        EntityId = offer.Id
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
        JobOffer offer,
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
                    EntityType = nameof(JobOffer),
                    EntityId = offer.Id
                },
                cancellationToken);
        }
        catch
        {
            // Notification failure must not
            // affect the business operation.
        }
    }

    private static JobOfferDto ToDto(
        JobOffer offer,
        JobApplication? application)
    {
        return new JobOfferDto
        {
            Id = offer.Id,
            JobApplicationId = offer.JobApplicationId,
            VacancyTitle = application?.JobVacancy?.TitleEn,
            CandidateName = application?.Candidate?.FullName,
            Salary = offer.Salary,
            StartDate = offer.StartDate,
            ExpiryDate = offer.ExpiryDate,
            Benefits = offer.Benefits,
            TermsNotes = offer.TermsNotes,
            Status = offer.Status,
            SentByUserId = offer.SentByUserId,
            SentOn = offer.SentOn,
            DecisionByUserId = offer.DecisionByUserId,
            DecidedOn = offer.DecidedOn,
            DecisionNotes = offer.DecisionNotes,
            IsActive = offer.IsActive
        };
    }

    private static JobOfferListDto ToListDto(
        JobOffer offer)
    {
        return new JobOfferListDto
        {
            Id = offer.Id,
            JobApplicationId = offer.JobApplicationId,
            VacancyTitle =
                offer.JobApplication?.JobVacancy?.TitleEn,
            CandidateName =
                offer.JobApplication?.Candidate?.FullName,
            Salary = offer.Salary,
            StartDate = offer.StartDate,
            ExpiryDate = offer.ExpiryDate,
            Status = offer.Status,
            SentOn = offer.SentOn,
            DecidedOn = offer.DecidedOn,
            IsActive = offer.IsActive
        };
    }
}
