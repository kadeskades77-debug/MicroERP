using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

public class SpecialLeaveCancellationEffectDto
{
    public int EmployeeLeaveId { get; set; }

    public LeaveStatus PriorStatus { get; set; }

    public DateTime CancelledOn { get; set; }
}
