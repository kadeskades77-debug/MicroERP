using MicroERP.Domin.Entities.EmployeeAttendance;

namespace MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Calculators;

public interface IAttendanceCalculator
{
    Task CalculateAsync(
        AttendanceRecord attendance,
        List<string>? errors = null,
        CancellationToken cancellationToken = default);
}