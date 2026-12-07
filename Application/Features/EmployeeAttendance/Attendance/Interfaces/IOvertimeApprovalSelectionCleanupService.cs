namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IOvertimeApprovalSelectionCleanupService
{
    /// <summary>
    /// Deletes approval-selection snapshots that expired more than the
    /// retention window ago, in bounded batches. Safe to rerun.
    /// </summary>
    Task<int> CleanupExpiredSelectionsAsync(
        CancellationToken cancellationToken = default);
}
