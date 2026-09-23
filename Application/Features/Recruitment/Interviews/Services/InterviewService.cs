using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;
using MicroERP.Application.Features.Recruitment.Interviews.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.Interviews.Services;

public class InterviewService : IInterviewService
{
    private readonly IApplicationDbContext _context;
    private readonly IInterviewQueries _interviewQueries;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;

    public InterviewService(
        IApplicationDbContext context,
        IInterviewQueries interviewQueries,
        IAuditService auditService,
        INotificationService notificationService)
    {
        _context = context;
        _interviewQueries = interviewQueries;
        _auditService = auditService;
        _notificationService = notificationService;
    }

    public async Task<Result<InterviewDto>> CreateAsync(
        CreateInterviewDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            dto.ScheduledOn = NormalizeUtc(dto.ScheduledOn);

            var application =
                await _interviewQueries.GetApplicationByIdAsync(
                    dto.JobApplicationId,
                    cancellationToken);

            if (application is null)
            {
                return Result<InterviewDto>.Failure(
                    "Job application not found.");
            }

            if (application.Status !=
                ApplicationStatus.Interviewing)
            {
                return Result<InterviewDto>.Failure(
                    "Job application must be in Interviewing " +
                    "status to schedule an interview.");
            }

            if (dto.InterviewerEmployeeId <= 0)
            {
                return Result<InterviewDto>.Failure(
                    "Interviewer is required.");
            }

            if (!await _interviewQueries.IsActiveEmployeeAsync(
                    dto.InterviewerEmployeeId,
                    cancellationToken))
            {
                return Result<InterviewDto>.Failure(
                    "Interviewer employee not found " +
                    "or is not active.");
            }

            if (!Enum.IsDefined(dto.InterviewType))
            {
                return Result<InterviewDto>.Failure(
                    "Invalid interview type.");
            }

            if (dto.ScheduledOn <= DateTime.UtcNow)
            {
                return Result<InterviewDto>.Failure(
                    "Scheduled date must be in the future.");
            }

            if (dto.DurationMinutes < 1 ||
                dto.DurationMinutes > 1440)
            {
                return Result<InterviewDto>.Failure(
                    "Duration must be between 1 and " +
                    "1440 minutes.");
            }

            if (dto.RoundNumber < 1)
            {
                return Result<InterviewDto>.Failure(
                    "Round number must be at least 1.");
            }

            var interview = new Interview
            {
                JobApplicationId = dto.JobApplicationId,
                InterviewType = dto.InterviewType,
                InterviewerEmployeeId =
                    dto.InterviewerEmployeeId,
                ScheduledOn = dto.ScheduledOn,
                DurationMinutes = dto.DurationMinutes,
                MeetingLink =
                    NormalizeOptional(dto.MeetingLink),
                Location =
                    NormalizeOptional(dto.Location),
                RoundNumber = dto.RoundNumber,
                Notes = NormalizeOptional(dto.Notes),
                Status = InterviewStatus.Scheduled
            };

            _context.Interviews.Add(interview);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(Interview),
                interview.Id.ToString(),
                null,
                new
                {
                    interview.JobApplicationId,
                    interview.InterviewType,
                    interview.InterviewerEmployeeId,
                    interview.ScheduledOn,
                    interview.DurationMinutes,
                    interview.MeetingLink,
                    interview.Location,
                    interview.Status,
                    interview.RoundNumber,
                    interview.Notes
                },
                cancellationToken);

            await NotifyInterviewTeamAsync(
                interview,
                application,
                "Interview Scheduled",
                $"An interview has been scheduled for " +
                $"{GetCandidateLabel(application)} " +
                $"on {interview.ScheduledOn:u}.",
                cancellationToken);

            var created =
                await _interviewQueries.GetByIdAsync(
                    interview.Id,
                    cancellationToken);

            return Result<InterviewDto>.Succeeded(
                ToDto(created ?? interview),
                "Interview scheduled successfully.");
        }
        catch (Exception)
        {
            return Result<InterviewDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<InterviewDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result<InterviewDto>.Failure(
                    "Interview not found.");

            return Result<InterviewDto>.Succeeded(
                ToDto(interview));
        }
        catch (Exception)
        {
            return Result<InterviewDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<
        Result<PagedResult<InterviewListDto>>> GetAllAsync(
        string? search,
        int? jobApplicationId,
        int? interviewerEmployeeId,
        InterviewStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _interviewQueries.GetPagedAsync(
                    search,
                    jobApplicationId,
                    interviewerEmployeeId,
                    status,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<InterviewListDto>>
                .Succeeded(
                    new PagedResult<InterviewListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<InterviewListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<Result> UpdateAsync(
        int id,
        UpdateInterviewDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            dto.ScheduledOn = NormalizeUtc(dto.ScheduledOn);

            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result.Failure(
                    "Interview not found.");

            if (interview.Status !=
                InterviewStatus.Scheduled)
            {
                return Result.Failure(
                    "Only scheduled interviews can be updated.");
            }

            if (interview.JobApplication is null)
                return Result.Failure(
                    "Job application not found.");

            if (interview.JobApplication.Status !=
                ApplicationStatus.Interviewing)
            {
                return Result.Failure(
                    "Job application must be in " +
                    "Interviewing status.");
            }

            if (dto.InterviewType.HasValue &&
                !Enum.IsDefined(dto.InterviewType.Value))
            {
                return Result.Failure(
                    "Invalid interview type.");
            }

            if (dto.InterviewerEmployeeId.HasValue)
            {
                if (dto.InterviewerEmployeeId.Value <= 0)
                {
                    return Result.Failure(
                        "Interviewer is required.");
                }

                if (!await _interviewQueries
                        .IsActiveEmployeeAsync(
                            dto.InterviewerEmployeeId.Value,
                            cancellationToken))
                {
                    return Result.Failure(
                        "Interviewer employee not found " +
                        "or is not active.");
                }
            }

            if (dto.ScheduledOn.HasValue &&
                dto.ScheduledOn.Value <= DateTime.UtcNow)
            {
                return Result.Failure(
                    "Scheduled date must be in the future.");
            }

            if (dto.DurationMinutes.HasValue &&
                (dto.DurationMinutes.Value < 1 ||
                 dto.DurationMinutes.Value > 1440))
            {
                return Result.Failure(
                    "Duration must be between 1 and " +
                    "1440 minutes.");
            }

            if (dto.RoundNumber.HasValue &&
                dto.RoundNumber.Value < 1)
            {
                return Result.Failure(
                    "Round number must be at least 1.");
            }

            var oldValues = new
            {
                interview.InterviewType,
                interview.InterviewerEmployeeId,
                interview.ScheduledOn,
                interview.DurationMinutes,
                interview.MeetingLink,
                interview.Location,
                interview.RoundNumber,
                interview.Notes
            };

            if (dto.InterviewType.HasValue)
                interview.InterviewType =
                    dto.InterviewType.Value;

            if (dto.InterviewerEmployeeId.HasValue)
                interview.InterviewerEmployeeId =
                    dto.InterviewerEmployeeId;

            if (dto.ScheduledOn.HasValue)
                interview.ScheduledOn =
                    dto.ScheduledOn.Value;

            if (dto.DurationMinutes.HasValue)
                interview.DurationMinutes =
                    dto.DurationMinutes.Value;

            if (dto.MeetingLink is not null)
                interview.MeetingLink =
                    NormalizeOptional(dto.MeetingLink);

            if (dto.Location is not null)
                interview.Location =
                    NormalizeOptional(dto.Location);

            if (dto.RoundNumber.HasValue)
                interview.RoundNumber =
                    dto.RoundNumber.Value;

            if (dto.Notes is not null)
                interview.Notes =
                    NormalizeOptional(dto.Notes);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(Interview),
                interview.Id.ToString(),
                oldValues,
                new
                {
                    interview.InterviewType,
                    interview.InterviewerEmployeeId,
                    interview.ScheduledOn,
                    interview.DurationMinutes,
                    interview.MeetingLink,
                    interview.Location,
                    interview.RoundNumber,
                    interview.Notes
                },
                cancellationToken);

            return Result.Succeeded(
                "Interview updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> RescheduleAsync(
        int id,
        RescheduleInterviewDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            dto.ScheduledOn = NormalizeUtc(dto.ScheduledOn);

            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result.Failure(
                    "Interview not found.");

            if (interview.Status !=
                InterviewStatus.Scheduled)
            {
                return Result.Failure(
                    "Only scheduled interviews can be " +
                    "rescheduled.");
            }

            if (dto.ScheduledOn <= DateTime.UtcNow)
            {
                return Result.Failure(
                    "Scheduled date must be in the future.");
            }

            var oldValues = new
            {
                interview.ScheduledOn
            };

            interview.ScheduledOn = dto.ScheduledOn;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.InterviewRescheduled,
                nameof(Interview),
                interview.Id.ToString(),
                oldValues,
                new
                {
                    interview.ScheduledOn
                },
                cancellationToken);

            await NotifyInterviewTeamAsync(
                interview,
                interview.JobApplication,
                "Interview Rescheduled",
                $"The interview for " +
                $"{GetCandidateLabel(interview.JobApplication)} " +
                $"has been rescheduled to " +
                $"{interview.ScheduledOn:u}.",
                cancellationToken);

            return Result.Succeeded(
                "Interview rescheduled successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> CancelAsync(
        int id,
        CancelInterviewDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result.Failure(
                    "Interview not found.");

            if (interview.Status !=
                InterviewStatus.Scheduled)
            {
                return Result.Failure(
                    "Only scheduled interviews can be " +
                    "cancelled.");
            }

            if (string.IsNullOrWhiteSpace(dto.CancelReason))
            {
                return Result.Failure(
                    "Cancel reason is required.");
            }

            var oldValues = new
            {
                interview.Status,
                interview.CancelReason
            };

            interview.Status = InterviewStatus.Cancelled;
            interview.CancelReason =
                dto.CancelReason.Trim();

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.InterviewCancelled,
                nameof(Interview),
                interview.Id.ToString(),
                oldValues,
                new
                {
                    interview.Status,
                    interview.CancelReason
                },
                cancellationToken);

            await NotifyInterviewTeamAsync(
                interview,
                interview.JobApplication,
                "Interview Cancelled",
                $"The interview for " +
                $"{GetCandidateLabel(interview.JobApplication)} " +
                $"has been cancelled.",
                cancellationToken);

            return Result.Succeeded(
                "Interview cancelled successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> CompleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result.Failure(
                    "Interview not found.");

            if (interview.Status !=
                InterviewStatus.Scheduled)
            {
                return Result.Failure(
                    "Only scheduled interviews can be " +
                    "completed.");
            }

            var oldValues = new
            {
                interview.Status,
                interview.CompletedOn
            };

            interview.Status = InterviewStatus.Completed;
            interview.CompletedOn = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.InterviewCompleted,
                nameof(Interview),
                interview.Id.ToString(),
                oldValues,
                new
                {
                    interview.Status,
                    interview.CompletedOn
                },
                cancellationToken);

            await NotifyInterviewTeamAsync(
                interview,
                interview.JobApplication,
                "Interview Completed",
                $"The interview for " +
                $"{GetCandidateLabel(interview.JobApplication)} " +
                $"has been completed.",
                cancellationToken);

            return Result.Succeeded(
                "Interview completed successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> NoShowAsync(
        int id,
        NoShowInterviewDto? dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var interview =
                await _interviewQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (interview is null)
                return Result.Failure(
                    "Interview not found.");

            if (interview.Status !=
                InterviewStatus.Scheduled)
            {
                return Result.Failure(
                    "Only scheduled interviews can be " +
                    "marked as no-show.");
            }

            var oldValues = new
            {
                interview.Status,
                interview.Notes
            };

            interview.Status = InterviewStatus.NoShow;

            if (dto?.Notes is not null)
                interview.Notes =
                    NormalizeOptional(dto.Notes);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                RecruitmentAuditActions.InterviewNoShow,
                nameof(Interview),
                interview.Id.ToString(),
                oldValues,
                new
                {
                    interview.Status,
                    interview.Notes
                },
                cancellationToken);

            await NotifyInterviewTeamAsync(
                interview,
                interview.JobApplication,
                "Interview No-Show",
                $"The interview for " +
                $"{GetCandidateLabel(interview.JobApplication)} " +
                $"was marked as no-show.",
                cancellationToken);

            return Result.Succeeded(
                "Interview marked as no-show.");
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

    private static string GetCandidateLabel(
        JobApplication? application)
    {
        return application?.Candidate?.FullName ??
               $"application #{application?.Id ?? 0}";
    }

    private async Task NotifyInterviewTeamAsync(
        Interview interview,
        JobApplication? application,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            var vacancy = application?.JobVacancy;

            var employeeIds =
                new[]
                {
                    interview.InterviewerEmployeeId,
                    vacancy?.HiringManagerEmployeeId,
                    vacancy?.RecruiterEmployeeId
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
                        EntityType = nameof(Interview),
                        EntityId = interview.Id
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

    private static InterviewDto ToDto(Interview interview)
    {
        return new InterviewDto
        {
            Id = interview.Id,
            JobApplicationId = interview.JobApplicationId,
            CandidateId =
                interview.JobApplication?.CandidateId,
            CandidateName =
                interview.JobApplication?.Candidate?.FullName,
            JobVacancyId =
                interview.JobApplication?.JobVacancyId,
            VacancyTitle =
                interview.JobApplication?.JobVacancy?.TitleEn,
            InterviewType = interview.InterviewType,
            InterviewerEmployeeId =
                interview.InterviewerEmployeeId,
            InterviewerName =
                interview.InterviewerEmployee?.User?.FullName,
            ScheduledOn = interview.ScheduledOn,
            DurationMinutes = interview.DurationMinutes,
            MeetingLink = interview.MeetingLink,
            Location = interview.Location,
            Status = interview.Status,
            RoundNumber = interview.RoundNumber,
            Notes = interview.Notes,
            CancelReason = interview.CancelReason,
            CompletedOn = interview.CompletedOn,
            Evaluation =
                interview.InterviewEvaluation is null
                    ? null
                    : ToEvaluationDto(
                        interview.InterviewEvaluation),
            IsActive = interview.IsActive
        };
    }

    private static InterviewEvaluationDto ToEvaluationDto(
        InterviewEvaluation evaluation)
    {
        return new InterviewEvaluationDto
        {
            Id = evaluation.Id,
            InterviewId = evaluation.InterviewId,
            OverallRating = evaluation.OverallRating,
            Recommendation = evaluation.Recommendation,
            TechnicalSkillsRating =
                evaluation.TechnicalSkillsRating,
            CommunicationRating =
                evaluation.CommunicationRating,
            CultureFitRating = evaluation.CultureFitRating,
            Strengths = evaluation.Strengths,
            Weaknesses = evaluation.Weaknesses,
            Comments = evaluation.Comments,
            EvaluatedByUserId =
                evaluation.EvaluatedByUserId,
            EvaluatedOn = evaluation.EvaluatedOn,
            IsActive = evaluation.IsActive
        };
    }

    private static InterviewListDto ToListDto(
        Interview interview)
    {
        return new InterviewListDto
        {
            Id = interview.Id,
            JobApplicationId = interview.JobApplicationId,
            CandidateName =
                interview.JobApplication?.Candidate?.FullName,
            InterviewType = interview.InterviewType,
            InterviewerEmployeeId =
                interview.InterviewerEmployeeId,
            InterviewerName =
                interview.InterviewerEmployee?.User?.FullName,
            ScheduledOn = interview.ScheduledOn,
            DurationMinutes = interview.DurationMinutes,
            Status = interview.Status,
            RoundNumber = interview.RoundNumber,
            Location = interview.Location,
            IsActive = interview.IsActive
        };
    }
}
