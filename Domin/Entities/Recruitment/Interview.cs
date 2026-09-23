using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class Interview : BaseEntity
{
    public int JobApplicationId { get; set; }

    public InterviewType InterviewType { get; set; } = InterviewType.Phone;

    public int? InterviewerEmployeeId { get; set; }

    public DateTime ScheduledOn { get; set; }

    public int DurationMinutes { get; set; }

    public string? MeetingLink { get; set; }

    public string? Location { get; set; }

    public InterviewStatus Status { get; set; } = InterviewStatus.Scheduled;

    public int RoundNumber { get; set; } = 1;

    public string? Notes { get; set; }

    public string? CancelReason { get; set; }

    public DateTime? CompletedOn { get; set; }

    public JobApplication JobApplication { get; set; } = null!;

    public Employee? InterviewerEmployee { get; set; }

    public InterviewEvaluation? InterviewEvaluation { get; set; }
}
