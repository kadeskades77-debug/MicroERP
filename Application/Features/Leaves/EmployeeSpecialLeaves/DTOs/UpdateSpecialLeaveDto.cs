namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

/// <summary>
/// Q11 (Agent 3): only the StartDate of a not-yet-started approved special
/// leave may be edited; duration (TotalDays) stays fixed and EndDate is
/// recalculated from it by <c>UpdateAsync</c>.
/// </summary>
public class UpdateSpecialLeaveDto
{
    public DateOnly StartDate { get; set; }
}
