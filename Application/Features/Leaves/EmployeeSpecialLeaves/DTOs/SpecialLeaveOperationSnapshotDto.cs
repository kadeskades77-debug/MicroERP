using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

public class SpecialLeaveOperationSnapshotDto
{
    public int SpecialLeaveId { get; set; }

    public int EmployeeId { get; set; }

    public string? OperationCorrelationReference { get; set; }

    public DateTime AppliedOn { get; set; }

    public List<SpecialLeaveOverlapDto> Overlaps { get; set; } = new();

    public List<SpecialLeaveBalanceImpactDto> BalanceImpacts { get; set; } = new();

    public List<SpecialLeaveCancellationEffectDto> Cancellations { get; set; } = new();
}
