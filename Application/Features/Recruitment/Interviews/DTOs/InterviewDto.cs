using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.DTOs;

public class InterviewDto
{
    public int Id { get; set; }

    public int JobApplicationId { get; set; }

    public int? CandidateId { get; set; }

    public string? CandidateName { get; set; }

    public int? JobVacancyId { get; set; }

    public string? VacancyTitle { get; set; }

    public InterviewType InterviewType { get; set; }

    public int? InterviewerEmployeeId { get; set; }

    public string? InterviewerName { get; set; }

    public DateTime ScheduledOn { get; set; }

    public int DurationMinutes { get; set; }

    public string? MeetingLink { get; set; }

    public string? Location { get; set; }

    public InterviewStatus Status { get; set; }

    public int RoundNumber { get; set; }

    public string? Notes { get; set; }

    public string? CancelReason { get; set; }

    public DateTime? CompletedOn { get; set; }

    public InterviewEvaluationDto? Evaluation { get; set; }

    public bool IsActive { get; set; }
}
