using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

public class SpecialLeaveBalanceImpactDto
{
    public LeaveType LeaveType { get; set; }

    public int Year { get; set; }

    public int RestoredDays { get; set; }
}
