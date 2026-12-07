namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;

public class BulkApproveOvertimeResultDto
{
    public int TotalRequested { get; set; }

    public int ApprovedCount { get; set; }

    public int SkippedCount { get; set; }

    public List<BulkApproveOvertimeItemResultDto> Approved { get; set; } = new();

    public List<BulkApproveOvertimeItemResultDto> Skipped { get; set; } = new();
}

public class BulkApproveOvertimeItemResultDto
{
    public int Id { get; set; }

    public string EmployeeName { get; set; } = null!;

    public string Reason { get; set; } = null!;
}
