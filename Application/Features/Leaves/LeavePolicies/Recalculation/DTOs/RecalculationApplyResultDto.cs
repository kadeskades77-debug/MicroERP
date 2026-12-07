namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

public class RecalculationApplyResultDto
{
    public int PolicyId { get; set; }


    public int LeaveTypeId { get; set; }


    public string LeaveType { get; set; } = null!;


    public int Year { get; set; }


    public DateTime ReferenceDate { get; set; }


    public int EmployeeCount { get; set; }


    public int ProcessedRowCount { get; set; }


    public int ChangedRowCount { get; set; }


    public int SkippedRowCount { get; set; }


    public int MissingRowReportCount { get; set; }


    public string Result { get; set; } = null!;
}
