using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;

public class CreateLeavePolicyDto
{
    public LeaveType LeaveType { get; set; }


    public decimal DaysPerMonth { get; set; }


    public int MaximumDaysPerYear { get; set; }


    public bool AllowNegativeBalance { get; set; }


    public int MaxNegativeDays { get; set; }


    public int MaximumDaysPerRequest { get; set; }
}
