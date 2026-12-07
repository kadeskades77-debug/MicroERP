namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;

public class OvertimeApprovalSelectionDto
{
    public string Token { get; set; } = string.Empty;

    public int EligibleCount { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>
    /// Display-only membership list. Bulk approval always resolves the
    /// persisted snapshot on the server; these IDs are never an execution
    /// input.
    /// </summary>
    public List<int> Ids { get; set; } = new();
}
