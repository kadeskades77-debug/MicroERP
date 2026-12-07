namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;

public class BulkApproveOvertimeDto
{
    /// <summary>Explicit-ID mode (existing clients).</summary>
    public List<int>? Ids { get; set; }

    /// <summary>
    /// Snapshot mode: opaque token returned by the approval-selection
    /// endpoint. When supplied, <see cref="Ids"/> is ignored.
    /// </summary>
    public string? SelectionToken { get; set; }

    /// <summary>
    /// Snapshot mode only: IDs the user unchecked from the captured set.
    /// Exclusions can only remove; unknown IDs are ignored.
    /// </summary>
    public List<int>? ExcludedIds { get; set; }
}
