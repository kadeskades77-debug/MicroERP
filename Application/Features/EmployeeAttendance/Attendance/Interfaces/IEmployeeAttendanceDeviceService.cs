using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IEmployeeAttendanceDeviceService
{
    Task<Result<EmployeeAttendanceDeviceDto>> CreateAsync(
        CreateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<EmployeeAttendanceDeviceDto>> UpdateAsync(
        int id,
        UpdateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<bool>> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<List<EmployeeAttendanceDeviceDto>>> GetByDeviceIdAsync(
        int deviceId,
        CancellationToken cancellationToken = default);

    Task<Result<List<EmployeeAttendanceDeviceDto>>> GetByEmployeeIdAsync(
        int employeeId,
        CancellationToken cancellationToken = default);
}
