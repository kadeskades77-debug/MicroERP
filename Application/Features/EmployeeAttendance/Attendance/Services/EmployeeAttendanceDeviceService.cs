using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class EmployeeAttendanceDeviceService : IEmployeeAttendanceDeviceService
{
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;

    public EmployeeAttendanceDeviceService(
        IApplicationDbContext context,
        IAuditService auditService)
    {
        _context = context;
        _auditService = auditService;
    }

    public async Task<Result<EmployeeAttendanceDeviceDto>> CreateAsync(
        CreateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var employee = await _context.Employees
                .FirstOrDefaultAsync(
                    x => x.Id == dto.EmployeeId,
                    cancellationToken);

            if (employee == null)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "Employee not found.");
            }

            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == dto.AttendanceDeviceId,
                    cancellationToken);

            if (device == null)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "Attendance device not found.");
            }

            if (device.IsDeleted)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "Cannot assign employee to a deleted device.");
            }

            var alreadyExists = await _context.EmployeeAttendanceDevices
                .AnyAsync(
                    x => x.EmployeeId == dto.EmployeeId &&
                         x.AttendanceDeviceId == dto.AttendanceDeviceId,
                    cancellationToken);

            if (alreadyExists)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "Employee is already assigned to this device.");
            }

            var deviceEmployeeIdExists = await _context.EmployeeAttendanceDevices
                .AnyAsync(
                    x => x.AttendanceDeviceId == dto.AttendanceDeviceId &&
                         x.DeviceEmployeeId == dto.DeviceEmployeeId,
                    cancellationToken);

            if (deviceEmployeeIdExists)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "This DeviceEmployeeId already exists on the specified device.");
            }

            var mapping = new EmployeeAttendanceDevice
            {
                EmployeeId = dto.EmployeeId,
                AttendanceDeviceId = dto.AttendanceDeviceId,
                DeviceEmployeeId = dto.DeviceEmployeeId
            };

            _context.EmployeeAttendanceDevices.Add(mapping);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(EmployeeAttendanceDevice),
                mapping.Id.ToString(),
                null,
                new
                {
                    mapping.EmployeeId,
                    mapping.AttendanceDeviceId,
                    mapping.DeviceEmployeeId
                },
                cancellationToken);

            return Result<EmployeeAttendanceDeviceDto>.Succeeded(
                new EmployeeAttendanceDeviceDto
                {
                    Id = mapping.Id,
                    EmployeeId = mapping.EmployeeId,
                    EmployeeName = $"{employee.User?.FullName}".Trim(),
                    AttendanceDeviceId = mapping.AttendanceDeviceId,
                    DeviceName = device.Name,
                    DeviceEmployeeId = mapping.DeviceEmployeeId
                },
                "Employee assigned to device successfully.");
        }
        catch (Exception)
        {
            return Result<EmployeeAttendanceDeviceDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<EmployeeAttendanceDeviceDto>> UpdateAsync(
        int id,
        UpdateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var mapping = await _context.EmployeeAttendanceDevices
                .Include(x => x.Employee).ThenInclude(x => x.User)
                .Include(x => x.AttendanceDevice)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (mapping == null)
            {
                return Result<EmployeeAttendanceDeviceDto>.Failure(
                    "Employee device mapping not found.");
            }

            var oldDeviceEmployeeId = mapping.DeviceEmployeeId;

            if (!string.IsNullOrWhiteSpace(dto.DeviceEmployeeId) &&
                dto.DeviceEmployeeId != mapping.DeviceEmployeeId)
            {
                var duplicateExists = await _context.EmployeeAttendanceDevices
                    .AnyAsync(
                        x => x.AttendanceDeviceId == mapping.AttendanceDeviceId &&
                             x.DeviceEmployeeId == dto.DeviceEmployeeId &&
                             x.Id != id,
                        cancellationToken);

                if (duplicateExists)
                {
                    return Result<EmployeeAttendanceDeviceDto>.Failure(
                        "This DeviceEmployeeId already exists on the specified device.");
                }

                mapping.DeviceEmployeeId = dto.DeviceEmployeeId;
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(EmployeeAttendanceDevice),
                mapping.Id.ToString(),
                new { DeviceEmployeeId = oldDeviceEmployeeId },
                new { mapping.DeviceEmployeeId },
                cancellationToken);

            return Result<EmployeeAttendanceDeviceDto>.Succeeded(
                new EmployeeAttendanceDeviceDto
                {
                    Id = mapping.Id,
                    EmployeeId = mapping.EmployeeId,
                    EmployeeName = $"{mapping.Employee?.User?.FullName}".Trim(),
                    AttendanceDeviceId = mapping.AttendanceDeviceId,
                    DeviceName = mapping.AttendanceDevice?.Name ?? string.Empty,
                    DeviceEmployeeId = mapping.DeviceEmployeeId
                },
                "Employee device mapping updated successfully.");
        }
        catch (Exception)
        {
            return Result<EmployeeAttendanceDeviceDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<bool>> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var mapping = await _context.EmployeeAttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (mapping == null)
            {
                return Result<bool>.Failure(
                    "Employee device mapping not found.");
            }

            _context.EmployeeAttendanceDevices.Remove(mapping);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(EmployeeAttendanceDevice),
                mapping.Id.ToString(),
                new
                {
                    mapping.EmployeeId,
                    mapping.AttendanceDeviceId,
                    mapping.DeviceEmployeeId
                },
                null,
                cancellationToken);

            return Result<bool>.Succeeded(
                true,
                "Employee device mapping deleted successfully.");
        }
        catch (Exception)
        {
            return Result<bool>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<List<EmployeeAttendanceDeviceDto>>> GetByDeviceIdAsync(
        int deviceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var mappings = await _context.EmployeeAttendanceDevices
                .AsNoTracking()
                .Include(x => x.Employee).ThenInclude(x => x.User)
                .Include(x => x.AttendanceDevice)
                .Where(x => x.AttendanceDeviceId == deviceId)
                .Select(x => new EmployeeAttendanceDeviceDto
                {
                    Id = x.Id,
                    EmployeeId = x.EmployeeId,
                    EmployeeName = x.Employee.User != null ? x.Employee.User.FullName : string.Empty,
                    AttendanceDeviceId = x.AttendanceDeviceId,
                    DeviceName = x.AttendanceDevice.Name,
                    DeviceEmployeeId = x.DeviceEmployeeId
                })
                .ToListAsync(cancellationToken);

            return Result<List<EmployeeAttendanceDeviceDto>>.Succeeded(mappings);
        }
        catch (Exception)
        {
            return Result<List<EmployeeAttendanceDeviceDto>>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<List<EmployeeAttendanceDeviceDto>>> GetByEmployeeIdAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var mappings = await _context.EmployeeAttendanceDevices
                .AsNoTracking()
                .Include(x => x.Employee).ThenInclude(x => x.User)
                .Include(x => x.AttendanceDevice)
                .Where(x => x.EmployeeId == employeeId)
                .Select(x => new EmployeeAttendanceDeviceDto
                {
                    Id = x.Id,
                    EmployeeId = x.EmployeeId,
                    EmployeeName = x.Employee.User != null ? x.Employee.User.FullName : string.Empty,
                    AttendanceDeviceId = x.AttendanceDeviceId,
                    DeviceName = x.AttendanceDevice.Name,
                    DeviceEmployeeId = x.DeviceEmployeeId
                })
                .ToListAsync(cancellationToken);

            return Result<List<EmployeeAttendanceDeviceDto>>.Succeeded(mappings);
        }
        catch (Exception)
        {
            return Result<List<EmployeeAttendanceDeviceDto>>.Failure(
                "An unexpected error occurred.");
        }
    }
}
