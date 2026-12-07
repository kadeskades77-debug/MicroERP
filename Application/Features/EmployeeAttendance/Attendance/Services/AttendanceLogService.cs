using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class AttendanceLogService : IAttendanceLogService
{
    private readonly IApplicationDbContext _context;
    private readonly IAttendanceOperationCoordinator _operationCoordinator;

    public AttendanceLogService(
        IApplicationDbContext context,
        IAttendanceOperationCoordinator operationCoordinator)
    {
        _context = context;
        _operationCoordinator = operationCoordinator;
    }

    public async Task<Result<AttendanceLogDto>> ReceiveAsync(
        CreateAttendanceLogDto dto,
        CancellationToken cancellationToken = default)
    {
        // Ingestion is gated ONLY while the runtime seeder is writing logs
        // (routine processing does not block ingestion). The seeder owns the
        // window, so device pushes arriving mid-run are rejected instead of
        // racing the seeder's read/insert pattern.
        if (_operationCoordinator.IsSeederRunning)
        {
            return Result<AttendanceLogDto>.Failure(
                "The attendance seeder is currently running. Please retry shortly.");
        }

        try
        {
            var device = await _context.AttendanceDevices
                .FirstOrDefaultAsync(
                    x => x.Id == dto.AttendanceDeviceId,
                    cancellationToken);

            if (device == null)
            {
                return Result<AttendanceLogDto>.Failure(
                    "Attendance device not found.");
            }

            if (device.IsDeleted)
            {
                return Result<AttendanceLogDto>.Failure(
                    "Cannot receive logs from a deleted device.");
            }

            if (!device.IsActiveDevice)
            {
                return Result<AttendanceLogDto>.Failure(
                    "Cannot receive logs from an inactive device.");
            }

            var mappingExists = await _context.EmployeeAttendanceDevices
                .AnyAsync(
                    x => x.AttendanceDeviceId == dto.AttendanceDeviceId &&
                         x.DeviceEmployeeId == dto.DeviceEmployeeId,
                    cancellationToken);

            if (!mappingExists)
            {
                return Result<AttendanceLogDto>.Failure(
                    "Employee device mapping not found for the supplied DeviceEmployeeId.");
            }

            if (!string.IsNullOrWhiteSpace(dto.TransactionId))
            {
                var duplicateExists = await _context.AttendanceLogs
                    .AnyAsync(
                        x => x.TransactionId == dto.TransactionId,
                        cancellationToken);

                if (duplicateExists)
                {
                    return Result<AttendanceLogDto>.Failure(
                        "A log with this TransactionId has already been received.");
                }
            }

            var log = new AttendanceLog
            {
                AttendanceDeviceId = dto.AttendanceDeviceId,
                DeviceEmployeeId = dto.DeviceEmployeeId,
                LogTime = dto.LogTime,
                Type = dto.Type,
                TransactionId = dto.TransactionId,
                RawData = dto.RawData,
                IsProcessed = false
            };

            _context.AttendanceLogs.Add(log);

            await _context.SaveChangesAsync(cancellationToken);

            var resultDto = new AttendanceLogDto
            {
                Id = log.Id,
                AttendanceDeviceId = log.AttendanceDeviceId,
                DeviceEmployeeId = log.DeviceEmployeeId,
                EmployeeId = log.EmployeeId,
                LogTime = log.LogTime,
                Type = log.Type,
                IsProcessed = log.IsProcessed
            };

            return Result<AttendanceLogDto>.Succeeded(
                resultDto,
                "Attendance log received successfully.");
        }
        catch (Exception)
        {
            return Result<AttendanceLogDto>.Failure(
                "An unexpected error occurred.");
        }
    }
}
