using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Queries;

public class AttendanceDeviceQueries : IAttendanceDeviceQueries
{
    private readonly IApplicationDbContext _context;

    public AttendanceDeviceQueries(
        IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<List<AttendanceDeviceDto>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await _context.AttendanceDevices
            .AsNoTracking()
            .Select(x => new AttendanceDeviceDto
            {
                Id = x.Id,
                Name = x.Name,
                DeviceCode = x.DeviceCode,
                IpAddress = x.IpAddress,
                Location = x.Location,
                IsActiveDevice = x.IsActiveDevice,
                ConnectionType = x.ConnectionType
            })
            .ToListAsync(cancellationToken);

        return Result<List<AttendanceDeviceDto>>
            .Succeeded(result);
    }

    public async Task<Result<AttendanceDeviceDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var device = await _context.AttendanceDevices
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new AttendanceDeviceDto
            {
                Id = x.Id,
                Name = x.Name,
                DeviceCode = x.DeviceCode,
                IpAddress = x.IpAddress,
                Location = x.Location,
                IsActiveDevice = x.IsActiveDevice,
                ConnectionType = x.ConnectionType
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (device == null)
        {
            return Result<AttendanceDeviceDto>
                .Failure("Attendance device not found");
        }

        return Result<AttendanceDeviceDto>
            .Succeeded(device);
    }

    public async Task<Result<PagedResult<AttendanceDeviceDto>>> GetPagedAsync(
        string? search,
        bool? isActive,
        DeviceConnectionType? connectionType,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.AttendanceDevices
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x =>
                x.Name.ToLower().Contains(term) ||
                x.DeviceCode.ToLower().Contains(term) ||
                (x.Location != null && x.Location.ToLower().Contains(term)));
        }

        if (isActive.HasValue)
        {
            query = query.Where(x => x.IsActiveDevice == isActive.Value);
        }

        if (connectionType.HasValue)
        {
            query = query.Where(x => x.ConnectionType == connectionType.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items = await query
            .OrderBy(x => x.Name)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AttendanceDeviceDto
            {
                Id = x.Id,
                Name = x.Name,
                DeviceCode = x.DeviceCode,
                IpAddress = x.IpAddress,
                Location = x.Location,
                IsActiveDevice = x.IsActiveDevice,
                ConnectionType = x.ConnectionType
            })
            .ToListAsync(cancellationToken);

        return Result<PagedResult<AttendanceDeviceDto>>
            .Succeeded(
                new PagedResult<AttendanceDeviceDto>(
                    items,
                    totalCount,
                    pageNumber,
                    pageSize));
    }

    public async Task<Result<List<AttendanceDeviceLookupDto>>> GetLookupAsync(
        CancellationToken cancellationToken = default)
    {
        var devices = await _context.AttendanceDevices
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => new AttendanceDeviceLookupDto
            {
                Id = x.Id,
                Name = x.Name,
                DeviceCode = x.DeviceCode,
                IsActiveDevice = x.IsActiveDevice
            })
            .ToListAsync(cancellationToken);

        return Result<List<AttendanceDeviceLookupDto>>
            .Succeeded(devices);
    }
}
