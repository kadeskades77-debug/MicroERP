using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Domin.Entities.EmployeeAttendance;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IOvertimeApprovalSelectionStore
{
    Task<OvertimeApprovalSelection> CreateAsync(
        string userId,
        IReadOnlyList<int> employeeOvertimeIds,
        OvertimeReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<OvertimeApprovalSelection?> GetAsync(
        string token,
        string userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically claims an unexpired, unconsumed token owned by
    /// <paramref name="userId"/>. Only one caller can win.
    /// </summary>
    Task<bool> ClaimAsync(
        string token,
        string userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        string token,
        string userId,
        CancellationToken cancellationToken = default);
}
