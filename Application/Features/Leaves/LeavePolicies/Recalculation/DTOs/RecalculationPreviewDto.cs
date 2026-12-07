namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

public class RecalculationPreviewDto
{
    public int PolicyId { get; set; }


    public int LeaveTypeId { get; set; }


    public string LeaveType { get; set; } = null!;


    public string LeaveTypeName { get; set; } = null!;


    public int Year { get; set; }


    public bool IsRecalculationApplicable { get; set; }


    public string Message { get; set; } = string.Empty;


    public string PreviewToken { get; set; } = string.Empty;


    public DateTime GeneratedOn { get; set; }


    public bool HasChanges { get; set; }


    public int EmployeeCount { get; set; }


    public int AffectedRowCount { get; set; }


    public int ChangedRowCount { get; set; }


    public int UnchangedRowCount { get; set; }


    public int MissingRowReportCount { get; set; }


    public int SkippedRowCount { get; set; }


    public List<RecalculationImpactRowDto> Rows { get; set; } = [];
}
