using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.DTOs;

public class CreateInterviewDto
{
    public int JobApplicationId { get; set; }

    public InterviewType InterviewType { get; set; }

    public int InterviewerEmployeeId { get; set; }

    public DateTime ScheduledOn { get; set; }

    public int DurationMinutes { get; set; }

    public string? MeetingLink { get; set; }

    public string? Location { get; set; }

    public int RoundNumber { get; set; } = 1;

    public string? Notes { get; set; }
}
