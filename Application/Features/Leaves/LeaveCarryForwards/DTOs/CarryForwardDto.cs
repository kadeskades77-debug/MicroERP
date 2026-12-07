namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

public class CarryForwardDto
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public int LeaveTypeId { get; set; }

    public string LeaveType { get; set; } = null!;

    public int SourceYear { get; set; }

    public int TargetYear { get; set; }

    public int EligibleDays { get; set; }

    public int StatusId { get; set; }

    public string Status { get; set; } = null!;

    public int? ApprovedDays { get; set; }

    public int ConsumedDays { get; set; }

    public int ExpiredDays { get; set; }

    public int RemainingDays { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly ValidTo { get; set; }

    public bool IsExpired { get; set; }

    public string? ApprovedByUserId { get; set; }

    public DateTime? ApprovedOn { get; set; }

    public string? RejectedByUserId { get; set; }

    public DateTime? RejectedOn { get; set; }

    public string? RejectionReason { get; set; }

    public DateTime? ExpiredOn { get; set; }

    public DateTime CreatedOn { get; set; }
}
