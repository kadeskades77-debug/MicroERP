using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class InterviewReportDto
{
    public int InterviewId { get; set; }

    public string CandidateName { get; set; } = null!;

    public string? VacancyTitle { get; set; }

    public InterviewType InterviewType { get; set; }

    public string? InterviewerName { get; set; }

    public DateTime ScheduledOn { get; set; }

    public int DurationMinutes { get; set; }

    public InterviewStatus Status { get; set; }

    public int RoundNumber { get; set; }

    public DateTime? CompletedOn { get; set; }

    public bool HasEvaluation { get; set; }

    public InterviewRecommendation? Recommendation { get; set; }
}
