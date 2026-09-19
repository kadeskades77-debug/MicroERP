using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Enums;
using MicroERP.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceDeviceService : IAttendanceDeviceService
{
    private readonly IApplicationDbContext _context;
    private readonly IAttendanceDeviceQueries _queries;
    private readonly IAuditService _auditService;

    public AttendanceDeviceService(
        IApplicationDbContext context,
        IAttendanceDeviceQueries queries,
        IAuditService auditService)
    {
        _context = context;
        _queries = queries;
        _auditService = auditService;
    }

    public async Task<Result<AttendanceDeviceDto>> CreateAsync(
        CreateAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var exists = await _context.AttendanceDevices
                .AnyAsync(
                    x => x.DeviceCode == dto.DeviceCode,
                    cancellationToken);

            if (exists)
            {
                return Result<AttendanceDeviceDto>
                    .Failure("Device code already exists.");
            }

            var device = new AttendanceDevice
            {
                Name = dto.Name,
                DeviceCode = dto.DeviceCode,
                IpAddress = dto.IpAddress,
                Location = dto.Location,
                ConnectionType = dto.ConnectionType,
                IsActiveDevice = true
            };

            _context.AttendanceDevices.Add(device);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(AttendanceDevice),
                device.Id.ToString(),
                null,
                new
                {
                    device.Name,
                    device.DeviceCode,
                    device.IpAddress,
                    device.Location,
                    device.ConnectionType,
                    device.IsActiveDevice
                },
                cancellationToken);

            return Result<AttendanceDeviceDto>.Succeeded(
                new AttendanceDeviceDto
                {
                    Id = device.Id,
                    Name = device.Name,
                    DeviceCode = device.DeviceCode,
                    IpAddress = device.IpAddress,
                    Location = device.Location,
                    ConnectionType = device.ConnectionType,
                    IsActiveDevice = device.IsActiveDevice
                },
                "Device created successfully.");
        }
        catch (Exception)
        {
            return Result<AttendanceDeviceDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<AttendanceDeviceDto>> UpdateAsync(
        int id,
        UpdateAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (device == null)
            {
                return Result<AttendanceDeviceDto>
                    .Failure("Device not found.");
            }

            var oldValues = new
            {
                device.Name,
                device.IpAddress,
                device.Location,
                device.ConnectionType,
                device.IsActiveDevice
            };

            if (!string.IsNullOrWhiteSpace(dto.Name))
                device.Name = dto.Name;

            if (!string.IsNullOrWhiteSpace(dto.IpAddress))
                device.IpAddress = dto.IpAddress;

            if (!string.IsNullOrWhiteSpace(dto.Location))
                device.Location = dto.Location;

            if (dto.IsActiveDevice.HasValue)
                device.IsActiveDevice = dto.IsActiveDevice.Value;

            if (dto.ConnectionType.HasValue)
                device.ConnectionType = dto.ConnectionType.Value;

            var newValues = new
            {
                device.Name,
                device.IpAddress,
                device.Location,
                device.ConnectionType,
                device.IsActiveDevice
            };

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(AttendanceDevice),
                device.Id.ToString(),
                oldValues,
                newValues,
                cancellationToken);

            return Result<AttendanceDeviceDto>.Succeeded(
                new AttendanceDeviceDto
                {
                    Id = device.Id,
                    Name = device.Name,
                    DeviceCode = device.DeviceCode,
                    IpAddress = device.IpAddress,
                    Location = device.Location,
                    ConnectionType = device.ConnectionType,
                    IsActiveDevice = device.IsActiveDevice
                },
                "Device updated successfully.");
        }
        catch (Exception)
        {
            return Result<AttendanceDeviceDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<bool>> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (device == null)
            {
                return Result<bool>
                    .Failure("Device not found.");
            }

            var oldValues = new
            {
                device.Name,
                device.DeviceCode,
                device.IpAddress,
                device.Location
            };

            device.IsDeleted = true;
            device.IsActiveDevice = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(AttendanceDevice),
                device.Id.ToString(),
                oldValues,
                new
                {
                    device.IsActive,
                    device.IsDeleted
                },
                cancellationToken);

            return Result<bool>.Succeeded(
                true,
                "Device deleted successfully.");
        }
        catch (Exception)
        {
            return Result<bool>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> ActivateAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == id && !x.IsDeleted,
                    cancellationToken);

            if (device == null)
            {
                return Result.Failure(
                    "Device not found.");
            }

            if (device.IsActiveDevice)
            {
                return Result.Failure(
                    "Device is already active.");
            }

            var oldValues = new { device.IsActiveDevice };

            device.IsActiveDevice = true;

            var newValues = new { device.IsActiveDevice };

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Activate,
                nameof(AttendanceDevice),
                device.Id.ToString(),
                oldValues,
                newValues,
                cancellationToken);

            return Result.Succeeded(
                "Device activated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> DeactivateAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == id && !x.IsDeleted,
                    cancellationToken);

            if (device == null)
            {
                return Result.Failure(
                    "Device not found.");
            }

            if (!device.IsActiveDevice)
            {
                return Result.Failure(
                    "Device is already inactive.");
            }

            var oldValues = new { device.IsActiveDevice };

            device.IsActiveDevice = false;

            var newValues = new { device.IsActiveDevice };

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Deactivate,
                nameof(AttendanceDevice),
                device.Id.ToString(),
                oldValues,
                newValues,
                cancellationToken);

            return Result.Succeeded(
                "Device deactivated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<PagedResult<AttendanceDeviceDto>>> GetAllPagedAsync(
        string? search,
        bool? isActive,
        DeviceConnectionType? connectionType,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _queries.GetPagedAsync(
                search,
                isActive,
                connectionType,
                pageNumber,
                pageSize,
                cancellationToken);
        }
        catch (Exception)
        {
            return Result<PagedResult<AttendanceDeviceDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<Result<List<AttendanceDeviceLookupDto>>> GetLookupAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _queries.GetLookupAsync(cancellationToken);
        }
        catch (Exception)
        {
            return Result<List<AttendanceDeviceLookupDto>>
                .Failure("An unexpected error occurred.");
        }
    }
}
