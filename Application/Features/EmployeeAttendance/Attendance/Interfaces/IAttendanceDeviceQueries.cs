using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IAttendanceDeviceQueries
{
    Task<Result<List<AttendanceDeviceDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<Result<AttendanceDeviceDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<AttendanceDeviceDto>>> GetPagedAsync(
        string? search,
        bool? isActive,
        DeviceConnectionType? connectionType,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<List<AttendanceDeviceLookupDto>>> GetLookupAsync(
        CancellationToken cancellationToken = default);
}
