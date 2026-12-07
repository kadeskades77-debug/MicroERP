using Micro_ERP.Controllers.Admin;
using MicroERP.Application;
using MicroERP.Application.Common.Attendance;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Wave 2 read-only companions of POST run: Status is a pure configuration
// and lease reflection, Preflight replicates the three run gates without
// acquiring the lease, auditing, or invoking the seeder. Both are advisory
// (always-200) and leave the database and the coordinator untouched; Run
// stays the only authoritative, audited, mutating action.
public sealed class AttendanceSeederStatusPreflightTests : IDisposable
{
    private readonly string _dbName =
        $"selfservice-seederstatus-{Guid.NewGuid()}";

    private readonly ServiceProvider _provider;
    private readonly AttendanceOperationCoordinator _coordinator;

    public AttendanceSeederStatusPreflightTests()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddApplication();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(_dbName));
        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());
        _coordinator = new AttendanceOperationCoordinator();
        services.AddSingleton<IAttendanceOperationCoordinator>(_coordinator);

        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

    private sealed class CapturingAuditService : IAuditService
    {
        public List<(string Action, string EntityName, object? NewValues)>
            Entries { get; } = new();

        public Exception? ThrowOnLog { get; set; }

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add((action, entityName, newValues));

            if (ThrowOnLog is not null)
            {
                throw ThrowOnLog;
            }

            return Task.CompletedTask;
        }

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) => throw new NotSupportedException();

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private void AddSeederDevice()
    {
        using var context = CreateContext();
        context.AttendanceDevices.Add(new AttendanceDevice
        {
            Id = 2,
            Name = "Seeded Device",
            DeviceCode = "SEED-2",
            IsActiveDevice = true,
        });
        context.SaveChanges();
    }

    private void AddPlantedAttendanceLog()
    {
        using var context = CreateContext();
        context.AttendanceLogs.Add(new AttendanceLog
        {
            AttendanceDeviceId = 2,
            DeviceEmployeeId = "E-PLANTED",
            LogTime = new DateTime(
                2026, 1, 5, 7, 30, 0, DateTimeKind.Utc),
            IsProcessed = false,
        });
        context.SaveChanges();
    }

    private ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_dbName)
            .Options);

    private (int Devices, int Logs) DbCounts()
    {
        using var context = CreateContext();
        return (
            context.AttendanceDevices.AsNoTracking().Count(),
            context.AttendanceLogs.AsNoTracking().Count());
    }

    private AttendanceSeederController CreateController(
        bool runtimeEnabled,
        CapturingAuditService audit) =>
        new(
            Options.Create(new AttendanceSeederOptions
            {
                RuntimeEnabled = runtimeEnabled,
            }),
            _provider.GetRequiredService<IServiceScopeFactory>(),
            _coordinator,
            audit);

    private static Result<T> PayloadOf<T>(IActionResult result) =>
        result switch
        {
            OkObjectResult ok => Assert.IsType<Result<T>>(ok.Value),
            BadRequestObjectResult bad =>
                Assert.IsType<Result<T>>(bad.Value),
            _ => throw new Xunit.Sdk.XunitException(
                $"Unexpected result type {result.GetType().Name}."),
        };

    private static Result PayloadOf(IActionResult result) =>
        result switch
        {
            OkObjectResult ok => Assert.IsType<Result>(ok.Value),
            BadRequestObjectResult bad =>
                Assert.IsType<Result>(bad.Value),
            _ => throw new Xunit.Sdk.XunitException(
                $"Unexpected result type {result.GetType().Name}."),
        };

    private static string? PayloadString(object? payload, string property) =>
        payload?.GetType().GetProperty(property)?.GetValue(payload)
            as string;

    private static object? PayloadValue(object? payload, string property) =>
        payload?.GetType().GetProperty(property)?.GetValue(payload);

    // ---------------------------------------------------------------
    // Status: pure reflection of the configuration gate and the lease.
    // ---------------------------------------------------------------

    [Fact]
    public void Status_ReflectsRuntimeEnabledAndReportsIdleWhenNoLease()
    {
        var audit = new CapturingAuditService();

        var disabled = CreateController(runtimeEnabled: false, audit);
        var disabledPayload =
            PayloadOf<AttendanceSeederStatusDto>(disabled.Status());

        Assert.True(disabledPayload.Success);
        Assert.NotNull(disabledPayload.Data);
        Assert.False(disabledPayload.Data!.RuntimeEnabled);
        Assert.False(disabledPayload.Data.IsRunning);

        var enabled = CreateController(runtimeEnabled: true, audit);
        var enabledPayload =
            PayloadOf<AttendanceSeederStatusDto>(enabled.Status());

        Assert.True(enabledPayload.Success);
        Assert.NotNull(enabledPayload.Data);
        Assert.True(enabledPayload.Data!.RuntimeEnabled);
        Assert.False(enabledPayload.Data.IsRunning);

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public void Status_WhileSeederLeaseHeld_ReportsRunningWithoutConsumingLease()
    {
        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var heldLease = Task.Run(() => _coordinator.TryEnterSeeder())
            .GetAwaiter().GetResult();
        Assert.NotNull(heldLease);
        Assert.True(_coordinator.IsSeederRunning);

        try
        {
            var payload =
                PayloadOf<AttendanceSeederStatusDto>(controller.Status());

            Assert.True(payload.Success);
            Assert.NotNull(payload.Data);
            Assert.True(payload.Data!.RuntimeEnabled);
            Assert.True(payload.Data.IsRunning);

            // The GET is read-only: the lease flag is unaffected by it.
            Assert.True(_coordinator.IsSeederRunning);
        }
        finally
        {
            heldLease!.Dispose();
        }

        // The lease was still held by the test and is now disposed:
        // Status neither acquired nor released anything.
        Assert.False(_coordinator.IsSeederRunning);

        var after =
            PayloadOf<AttendanceSeederStatusDto>(controller.Status());

        Assert.True(after.Success);
        Assert.False(after.Data!.IsRunning);

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public void Status_WritesNoAuditRowsAndLeavesAttendanceTablesUntouched()
    {
        AddSeederDevice();
        AddPlantedAttendanceLog();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var before = DbCounts();
        Assert.Equal(1, before.Devices);
        Assert.Equal(1, before.Logs);

        var payload = PayloadOf<AttendanceSeederStatusDto>(controller.Status());

        Assert.True(payload.Success);
        Assert.Empty(audit.Entries);

        var after = DbCounts();
        Assert.Equal(before.Devices, after.Devices);
        Assert.Equal(before.Logs, after.Logs);
        Assert.False(_coordinator.IsSeederRunning);
    }

    // ---------------------------------------------------------------
    // Preflight: advisory replication of the three run gates.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Preflight_WhenEnabledDevicePresentAndIdle_ReportsReadyToRun()
    {
        AddSeederDevice();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var payload = PayloadOf<AttendanceSeederPreflightDto>(
            await controller.Preflight(CancellationToken.None));

        Assert.True(payload.Success);
        Assert.NotNull(payload.Data);

        var dto = payload.Data!;
        Assert.True(dto.RuntimeEnabled);
        Assert.False(dto.IsRunning);
        Assert.True(dto.DevicePresent);
        Assert.Null(dto.BlockReason);
        Assert.True(dto.ReadyToRun);

        Assert.Empty(audit.Entries);
        Assert.False(_coordinator.IsSeederRunning);
    }

    [Fact]
    public async Task Preflight_WhenRuntimeDisabled_BlocksWithConfigurationDisabled()
    {
        // No device planted: ConfigurationDisabled must win over
        // MissingDevice, pinning the documented blockReason priority.
        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: false, audit);

        var payload = PayloadOf<AttendanceSeederPreflightDto>(
            await controller.Preflight(CancellationToken.None));

        Assert.True(payload.Success);
        Assert.NotNull(payload.Data);

        var dto = payload.Data!;
        Assert.False(dto.RuntimeEnabled);
        Assert.False(dto.IsRunning);
        Assert.False(dto.DevicePresent);
        Assert.Equal("ConfigurationDisabled", dto.BlockReason);
        Assert.False(dto.ReadyToRun);

        Assert.Empty(audit.Entries);
        Assert.False(_coordinator.IsSeederRunning);
    }

    [Fact]
    public async Task Preflight_WhenSeederDeviceMissing_BlocksWithMissingDevice()
    {
        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var payload = PayloadOf<AttendanceSeederPreflightDto>(
            await controller.Preflight(CancellationToken.None));

        Assert.True(payload.Success);
        Assert.NotNull(payload.Data);

        var dto = payload.Data!;
        Assert.True(dto.RuntimeEnabled);
        Assert.False(dto.IsRunning);
        Assert.False(dto.DevicePresent);
        Assert.Equal("MissingDevice", dto.BlockReason);
        Assert.False(dto.ReadyToRun);

        Assert.Empty(audit.Entries);
        Assert.False(_coordinator.IsSeederRunning);
    }

    [Fact]
    public async Task Preflight_WhileSeederLeaseHeld_BlocksWithConcurrencyConflictWithoutSideEffects()
    {
        AddSeederDevice();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var heldLease = Task.Run(() => _coordinator.TryEnterSeeder())
            .GetAwaiter().GetResult();
        Assert.NotNull(heldLease);
        Assert.True(_coordinator.IsSeederRunning);

        try
        {
            // Advisory: the call completes normally and never throws.
            var payload = PayloadOf<AttendanceSeederPreflightDto>(
                await controller.Preflight(CancellationToken.None));

            Assert.True(payload.Success);
            Assert.NotNull(payload.Data);

            var dto = payload.Data!;
            Assert.True(dto.RuntimeEnabled);
            Assert.True(dto.IsRunning);
            Assert.True(dto.DevicePresent);
            Assert.Equal("ConcurrencyConflict", dto.BlockReason);
            Assert.False(dto.ReadyToRun);

            // The GET neither acquired nor released the lease.
            Assert.True(_coordinator.IsSeederRunning);
        }
        finally
        {
            heldLease!.Dispose();
        }

        Assert.False(_coordinator.IsSeederRunning);

        var processing = _coordinator.TryEnterProcessing();
        Assert.NotNull(processing);
        processing!.Dispose();

        var after = PayloadOf<AttendanceSeederPreflightDto>(
            await controller.Preflight(CancellationToken.None));

        Assert.True(after.Success);
        Assert.False(after.Data!.IsRunning);
        Assert.True(after.Data.ReadyToRun);
        Assert.Null(after.Data.BlockReason);

        Assert.Empty(audit.Entries);
    }

    // ---------------------------------------------------------------
    // Both GETs: no audit rows, no attendance row mutations.
    // ---------------------------------------------------------------

    [Fact]
    public async Task BothGetEndpoints_ProduceNoAuditRowsAndNoAttendanceMutations()
    {
        AddSeederDevice();
        AddPlantedAttendanceLog();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var before = DbCounts();
        Assert.Equal(1, before.Devices);
        Assert.Equal(1, before.Logs);

        var status = PayloadOf<AttendanceSeederStatusDto>(
            controller.Status());
        var preflight = PayloadOf<AttendanceSeederPreflightDto>(
            await controller.Preflight(CancellationToken.None));

        Assert.True(status.Success);
        Assert.True(preflight.Success);

        Assert.Empty(audit.Entries);

        var after = DbCounts();
        Assert.Equal(before.Devices, after.Devices);
        Assert.Equal(before.Logs, after.Logs);
        Assert.False(_coordinator.IsSeederRunning);
    }

    // ---------------------------------------------------------------
    // Run remains the authoritative, audited, mutating action.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhileSeederLeaseHeldElsewhere_StillFailsWithConflictAndOneAuditRow()
    {
        AddSeederDevice();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var heldLease = Task.Run(() => _coordinator.TryEnterSeeder())
            .GetAwaiter().GetResult();
        Assert.NotNull(heldLease);
        Assert.True(_coordinator.IsSeederRunning);

        try
        {
            var result = await controller.Run(CancellationToken.None);

            var payload = PayloadOf(result);
            Assert.False(payload.Success);
            Assert.Contains("already in progress", payload.Message);

            var entry = Assert.Single(audit.Entries);
            Assert.Equal(AuditActions.Run, entry.Action);
            Assert.Equal(
                nameof(AttendanceSeederController),
                entry.EntityName);
            Assert.False(
                (bool?)PayloadValue(entry.NewValues, "Success") ?? true);
            Assert.Equal(
                "ConcurrencyConflict",
                PayloadString(entry.NewValues, "RejectionReason"));
        }
        finally
        {
            heldLease!.Dispose();
        }

        Assert.False(_coordinator.IsSeederRunning);
    }
}
