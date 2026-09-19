namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;

public class LeavePolicyDto
{
    public int Id { get; set; }


    public int LeaveTypeId { get; set; }

    public string LeaveType { get; set; } = null!;


    public decimal DaysPerMonth { get; set; }


    public int MaximumDaysPerYear { get; set; }


    public bool AllowNegativeBalance { get; set; }


    public int MaxNegativeDays { get; set; }


    public bool RequiresBalance { get; set; }
}