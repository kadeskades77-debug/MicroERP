using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

public class SpecialLeaveOverlapDto
{
    public int EmployeeLeaveId { get; set; }

    public LeaveType LeaveType { get; set; }

    public int Days { get; set; }
}
