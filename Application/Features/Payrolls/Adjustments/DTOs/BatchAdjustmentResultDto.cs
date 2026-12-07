using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.Adjustments.DTOs;

public class BatchAdjustmentResultDto
{
    public PayrollAdjustmentTargetingMode TargetingMode { get; set; }

    public int RequestedCount { get; set; }

    public int SkippedDuplicateCount { get; set; }

    public int CreatedCount { get; set; }

    public List<PayrollAdjustmentDto> Created { get; set; } = [];

    public List<BatchAdjustmentSkipDto> Skipped { get; set; } = [];
}

public class BatchAdjustmentSkipDto
{
    public int EmployeeId { get; set; }

    public string Reason { get; set; } = null!;
}
