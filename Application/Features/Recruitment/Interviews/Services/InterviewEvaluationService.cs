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

public class InterviewEvaluationService
    : IInterviewEvaluationService
{
    private readonly IApplicationDbContext _context;
    private readonly IInterviewQueries _interviewQueries;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public InterviewEvaluationService(
        IApplicationDbContext context,
        IInterviewQueries interviewQueries,
        IAuditService auditService,
        INotificationService notificationService,
        ICurrentUserService currentUser)
    {
        _context = context;
        _interviewQueries = interviewQueries;
        _auditService = auditService;
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    public async Task<Result<InterviewEvaluationDto>> CreateAsync(
        CreateInterviewEvaluationDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (dto.InterviewId <= 0)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Interview is required.");
            }

            var interview =
                await _interviewQueries.GetByIdAsync(
                    dto.InterviewId,
                    cancellationToken);

            if (interview is null)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Interview not found.");
            }

            if (interview.Status !=
                InterviewStatus.Completed)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Interview must be completed before " +
                    "evaluation.");
            }

            if (await _interviewQueries
                    .EvaluationExistsAsync(
                        dto.InterviewId,
                        cancellationToken))
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "An evaluation already exists " +
                    "for this interview.");
            }

            var ratingError =
                ValidateRatings(
                    dto.OverallRating,
                    dto.TechnicalSkillsRating,
                    dto.CommunicationRating,
                    dto.CultureFitRating);

            if (ratingError is not null)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    ratingError);
            }

            if (!Enum.IsDefined(dto.Recommendation))
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Invalid recommendation.");
            }

            var evaluation = new InterviewEvaluation
            {
                InterviewId = dto.InterviewId,
                OverallRating = dto.OverallRating,
                Recommendation = dto.Recommendation,
                TechnicalSkillsRating =
                    dto.TechnicalSkillsRating,
                CommunicationRating =
                    dto.CommunicationRating,
                CultureFitRating = dto.CultureFitRating,
                Strengths =
                    NormalizeOptional(dto.Strengths),
                Weaknesses =
                    NormalizeOptional(dto.Weaknesses),
                Comments =
                    NormalizeOptional(dto.Comments),
                EvaluatedByUserId = _currentUser.UserId,
                EvaluatedOn = DateTime.UtcNow
            };

            _context.InterviewEvaluations.Add(evaluation);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(InterviewEvaluation),
                evaluation.Id.ToString(),
                null,
                new
                {
                    evaluation.InterviewId,
                    evaluation.OverallRating,
                    evaluation.Recommendation,
                    evaluation.TechnicalSkillsRating,
                    evaluation.CommunicationRating,
                    evaluation.CultureFitRating,
                    evaluation.Strengths,
                    evaluation.Weaknesses,
                    evaluation.Comments,
                    evaluation.EvaluatedByUserId,
                    evaluation.EvaluatedOn
                },
                cancellationToken);

            await NotifyVacancyTeamAsync(
                interview,
                "Interview Evaluation Recorded",
                $"An evaluation has been recorded for " +
                $"the interview of " +
                $"{GetCandidateLabel(interview)}.",
                evaluation.Id,
                cancellationToken);

            return Result<InterviewEvaluationDto>.Succeeded(
                ToDto(evaluation),
                "Evaluation created successfully.");
        }
        catch (Exception)
        {
            return Result<InterviewEvaluationDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<InterviewEvaluationDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var evaluation =
                await _interviewQueries
                    .GetEvaluationByIdAsync(
                        id,
                        cancellationToken);

            if (evaluation is null)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Evaluation not found.");
            }

            return Result<InterviewEvaluationDto>.Succeeded(
                ToDto(evaluation));
        }
        catch (Exception)
        {
            return Result<InterviewEvaluationDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<InterviewEvaluationDto>>
        GetByInterviewIdAsync(
            int interviewId,
            CancellationToken cancellationToken = default)
    {
        try
        {
            var evaluation =
                await _interviewQueries
                    .GetEvaluationByInterviewIdAsync(
                        interviewId,
                        cancellationToken);

            if (evaluation is null)
            {
                return Result<InterviewEvaluationDto>.Failure(
                    "Evaluation not found for this interview.");
            }

            return Result<InterviewEvaluationDto>.Succeeded(
                ToDto(evaluation));
        }
        catch (Exception)
        {
            return Result<InterviewEvaluationDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> UpdateAsync(
        int id,
        UpdateInterviewEvaluationDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var evaluation =
                await _interviewQueries
                    .GetEvaluationByIdAsync(
                        id,
                        cancellationToken);

            if (evaluation is null)
                return Result.Failure(
                    "Evaluation not found.");

            if (evaluation.Interview?.JobApplication is null)
                return Result.Failure(
                    "Job application not found.");

            if (evaluation.Interview.JobApplication.Status !=
                ApplicationStatus.Interviewing)
            {
                return Result.Failure(
                    "Evaluation can only be updated while " +
                    "the job application is in " +
                    "Interviewing status.");
            }

            var ratingError =
                ValidateRatings(
                    dto.OverallRating,
                    dto.TechnicalSkillsRating,
                    dto.CommunicationRating,
                    dto.CultureFitRating,
                    requireOverall: false);

            if (ratingError is not null)
                return Result.Failure(ratingError);

            if (dto.Recommendation.HasValue &&
                !Enum.IsDefined(dto.Recommendation.Value))
            {
                return Result.Failure(
                    "Invalid recommendation.");
            }

            var oldValues = new
            {
                evaluation.OverallRating,
                evaluation.Recommendation,
                evaluation.TechnicalSkillsRating,
                evaluation.CommunicationRating,
                evaluation.CultureFitRating,
                evaluation.Strengths,
                evaluation.Weaknesses,
                evaluation.Comments
            };

            if (dto.OverallRating.HasValue)
                evaluation.OverallRating =
                    dto.OverallRating.Value;

            if (dto.Recommendation.HasValue)
                evaluation.Recommendation =
                    dto.Recommendation.Value;

            if (dto.TechnicalSkillsRating.HasValue)
                evaluation.TechnicalSkillsRating =
                    dto.TechnicalSkillsRating;

            if (dto.CommunicationRating.HasValue)
                evaluation.CommunicationRating =
                    dto.CommunicationRating;

            if (dto.CultureFitRating.HasValue)
                evaluation.CultureFitRating =
                    dto.CultureFitRating;

            if (dto.Strengths is not null)
                evaluation.Strengths =
                    NormalizeOptional(dto.Strengths);

            if (dto.Weaknesses is not null)
                evaluation.Weaknesses =
                    NormalizeOptional(dto.Weaknesses);

            if (dto.Comments is not null)
                evaluation.Comments =
                    NormalizeOptional(dto.Comments);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(InterviewEvaluation),
                evaluation.Id.ToString(),
                oldValues,
                new
                {
                    evaluation.OverallRating,
                    evaluation.Recommendation,
                    evaluation.TechnicalSkillsRating,
                    evaluation.CommunicationRating,
                    evaluation.CultureFitRating,
                    evaluation.Strengths,
                    evaluation.Weaknesses,
                    evaluation.Comments
                },
                cancellationToken);

            return Result.Succeeded(
                "Evaluation updated successfully.");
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

    private static string? ValidateRatings(
        decimal? overallRating,
        decimal? technicalRating,
        decimal? communicationRating,
        decimal? cultureFitRating,
        bool requireOverall = true)
    {
        if (requireOverall &&
            (!overallRating.HasValue ||
             overallRating.Value < 1 ||
             overallRating.Value > 5))
        {
            return "Overall rating must be between 1 and 5.";
        }

        if (overallRating.HasValue &&
            (overallRating.Value < 1 ||
             overallRating.Value > 5))
        {
            return "Overall rating must be between 1 and 5.";
        }

        if (technicalRating.HasValue &&
            (technicalRating.Value < 1 ||
             technicalRating.Value > 5))
        {
            return "Technical skills rating must be " +
                   "between 1 and 5.";
        }

        if (communicationRating.HasValue &&
            (communicationRating.Value < 1 ||
             communicationRating.Value > 5))
        {
            return "Communication rating must be " +
                   "between 1 and 5.";
        }

        if (cultureFitRating.HasValue &&
            (cultureFitRating.Value < 1 ||
             cultureFitRating.Value > 5))
        {
            return "Culture fit rating must be " +
                   "between 1 and 5.";
        }

        return null;
    }

    private static string GetCandidateLabel(
        Interview interview)
    {
        return interview.JobApplication?.Candidate?.FullName ??
               $"application #{interview.JobApplicationId}";
    }

    private async Task NotifyVacancyTeamAsync(
        Interview interview,
        string title,
        string message,
        int evaluationId,
        CancellationToken cancellationToken)
    {
        try
        {
            var vacancy =
                interview.JobApplication?.JobVacancy;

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
                        EntityType =
                            nameof(InterviewEvaluation),
                        EntityId = evaluationId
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

    private static InterviewEvaluationDto ToDto(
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
}
