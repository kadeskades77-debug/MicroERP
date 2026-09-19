using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;

public interface IAttendanceDeviceService
{
    Task<Result<AttendanceDeviceDto>> CreateAsync(
        CreateAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<AttendanceDeviceDto>> UpdateAsync(
        int id,
        UpdateAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> ActivateAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> DeactivateAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<bool>> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<AttendanceDeviceDto>>> GetAllPagedAsync(
        string? search,
        bool? isActive,
        DeviceConnectionType? connectionType,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<List<AttendanceDeviceLookupDto>>> GetLookupAsync(
        CancellationToken cancellationToken = default);
}
