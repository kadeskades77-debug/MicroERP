namespace MicroERP.Application.Features.Payrolls.DTOs;

public class PayrollValidationResultDto
{
    public int PeriodId { get; set; }
    public string PeriodName { get; set; } = null!;
    public bool IsValid { get; set; }
    public List<PayrollValidationIssueDto> Errors { get; set; } = [];
    public List<PayrollValidationIssueDto> Warnings { get; set; } = [];
    public List<PayrollValidationIssueDto> Passed { get; set; } = [];
    public PayrollValidationSummaryDto Summary { get; set; } = new();
    public DateTime ValidatedAt { get; set; }
}

public class PayrollValidationSummaryDto
{
    public int TotalChecked { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public int PassedCount { get; set; }
}
