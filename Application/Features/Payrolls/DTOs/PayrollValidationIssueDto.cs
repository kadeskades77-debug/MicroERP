namespace MicroERP.Application.Features.Payrolls.DTOs;

public class PayrollValidationIssueDto
{
    public string Code { get; set; } = null!;
    public string Severity { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string Category { get; set; } = null!;
    public int? EmployeeId { get; set; }
    public string? EmployeeName { get; set; }
}
