using MicroERP.Application.Common.Attendance;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Domain.Audit;
using MicroERP.Infrastructure.Identity;
using MicroERP.Persistence.Seed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Micro_ERP.Controllers.Admin;

/// <summary>
/// SuperAdmin-only runtime entry point for the legacy attendance seeder.
/// Fail-closed: refuses to run unless "AttendanceSeeder:RuntimeEnabled" is
/// true, unless the seeder's target device (Id 2) exists, and unless the
/// shared in-process attendance operation lease can be taken immediately.
/// Every request is audited exactly once, including refusals.
/// </summary>
[Route("api/admin/attendance-seeder")]
[ApiController]
[Authorize]
[Authorize(Policy = SystemPolicies.SuperAdminPortalAccess)]
public class AttendanceSeederController : BaseApiController
{
    /// <summary>
    /// The device the seeder operates on; mirrors the seeder's own
    /// <c>Id == 2</c> guard so the pre-check and the run agree.
    /// </summary>
    private const int SeederDeviceId = 2;

    private readonly IOptions<AttendanceSeederOptions> _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAttendanceOperationCoordinator _coordinator;
    private readonly IAuditService _auditService;

    public AttendanceSeederController(
        IOptions<AttendanceSeederOptions> options,
        IServiceScopeFactory scopeFactory,
        IAttendanceOperationCoordinator coordinator,
        IAuditService auditService)
    {
        _options = options;
        _scopeFactory = scopeFactory;
        _coordinator = coordinator;
        _auditService = auditService;
    }

    /// <summary>
    /// Runs the attendance seeder against the application database.
    /// Synchronous in-process execution (same precedent as the attendance
    /// test endpoints); the lease blocks overlapping seeder/processing runs
    /// for this instance only.
    /// </summary>
    [HttpPost("run")]
    public async Task<IActionResult> Run(
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var success = false;
        string message = string.Empty;
        string? rejectionReason = null;

        if (!_options.Value.RuntimeEnabled)
        {
            rejectionReason = "ConfigurationDisabled";
            message =
                "The attendance seeder runtime endpoint is disabled by " +
                "configuration (AttendanceSeeder:RuntimeEnabled).";
        }
        else
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();

                var context =
                    scope.ServiceProvider
                        .GetRequiredService<IApplicationDbContext>();

                // Read-only pre-check mirroring the seeder's own guard, so
                // a missing device is reported instead of a silent no-op.
                var deviceExists =
                    await context.AttendanceDevices
                        .AsNoTracking()
                        .AnyAsync(
                            x => x.Id == SeederDeviceId,
                            cancellationToken);

                if (!deviceExists)
                {
                    rejectionReason = "MissingDevice";
                    message =
                        "Attendance device " + SeederDeviceId +
                        " was not found; the seeder has nothing to run.";
                }
                else
                {
                    // Fail-fast exclusive lease; also flips the receive
                    // gate for the duration of the run.
                    using var lease =
                        _coordinator.TryEnterSeeder();

                    if (lease is null)
                    {
                        rejectionReason = "ConcurrencyConflict";
                        message =
                            "Another attendance operation is already in " +
                            "progress. Please retry after it completes.";
                    }
                    else
                    {
                        try
                        {
                            await AttendanceLogSeeder.SeedAsync(
                                context,
                                scope.ServiceProvider,
                                cancellationToken);

                            success = true;
                            message = "Attendance seeder completed.";
                        }
                        catch (Exception ex)
                        {
                            success = false;
                            message =
                                "Attendance seeder failed: " + ex.Message;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                success = false;
                message =
                    "Attendance seeder failed: " + ex.Message;
            }
        }

        var completedAt = DateTimeOffset.UtcNow;

        var auditPayload = new
        {
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Success = success,
            Message = message,
            RejectionReason = rejectionReason
        };

        // One audit row per request. A logging failure must never turn a
        // completed run into a reported failure (or vice versa), so it is
        // captured as a note appended to the response message.
        var auditNote = string.Empty;

        try
        {
            await _auditService.LogAsync(
                AuditActions.Run,
                nameof(AttendanceSeederController),
                entityId: null,
                oldValues: null,
                newValues: auditPayload,
                cancellationToken);
        }
        catch (Exception ex)
        {
            auditNote = " [Audit logging failed: " + ex.Message + "]";
        }

        var result = success
            ? Result.Succeeded(message + auditNote)
            : Result.Failure(message + auditNote);

        return HandleResult(result);
    }

    /// <summary>
    /// Read-only runtime status of the attendance seeder: configuration
    /// gate plus in-process lease state. Never touches the database.
    /// </summary>
    [HttpGet("status")]
    public IActionResult Status()
    {
        var dto = new AttendanceSeederStatusDto
        {
            RuntimeEnabled = _options.Value.RuntimeEnabled,
            IsRunning = _coordinator.IsSeederRunning
        };

        return HandleResult(Result<AttendanceSeederStatusDto>.Succeeded(dto));
    }

    /// <summary>
    /// Read-only preflight replication of the three run gates
    /// (configuration, device presence, concurrency) without acquiring the
    /// lease or invoking the seeder. Database failures surface as unhandled
    /// exceptions so the middleware reports a 500.
    /// </summary>
    [HttpGet("preflight")]
    public async Task<IActionResult> Preflight(CancellationToken cancellationToken)
    {
        var runtimeEnabled = _options.Value.RuntimeEnabled;
        var isRunning = _coordinator.IsSeederRunning;

        using var scope = _scopeFactory.CreateScope();

        var context =
            scope.ServiceProvider
                .GetRequiredService<IApplicationDbContext>();

        var devicePresent =
            await context.AttendanceDevices
                .AsNoTracking()
                .AnyAsync(
                    x => x.Id == SeederDeviceId,
                    cancellationToken);

        string? blockReason =
            !runtimeEnabled ? "ConfigurationDisabled" :
            !devicePresent ? "MissingDevice" :
            isRunning ? "ConcurrencyConflict" :
            null;

        var dto = new AttendanceSeederPreflightDto
        {
            RuntimeEnabled = runtimeEnabled,
            IsRunning = isRunning,
            DevicePresent = devicePresent,
            BlockReason = blockReason,
            ReadyToRun = blockReason is null
        };

        return HandleResult(Result<AttendanceSeederPreflightDto>.Succeeded(dto));
    }
}
