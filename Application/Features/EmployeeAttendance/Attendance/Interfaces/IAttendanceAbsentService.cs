

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces
{
    public interface IAttendanceAbsentService
    {
        Task CreateAbsentRecordsAsync(
        DateOnly date,
        CancellationToken cancellationToken = default);

        Task CreateAbsentRecordsForScopeAsync(
        DateOnly date,
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken = default);
    }
}
