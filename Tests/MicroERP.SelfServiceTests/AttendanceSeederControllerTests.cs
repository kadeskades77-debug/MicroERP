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

// Runtime endpoint facts: fail-closed configuration gate, read-only device
// pre-check, fail-fast concurrency refusal, neutral success reporting, and
// exactly one audit row per request whose failure never flips the outcome.
public sealed class AttendanceSeederControllerTests : IDisposable
{
    private readonly string _dbName =
        $"selfservice-seederctl-{Guid.NewGuid()}";

    private readonly ServiceProvider _provider;
    private readonly AttendanceOperationCoordinator _coordinator;

    public AttendanceSeederControllerTests()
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

    private ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_dbName)
            .Options);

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
    // Gate 1: configuration (fail-closed, checked before anything else).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhenRuntimeDisabled_FailsClosedAndAuditsRefusal()
    {
        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: false, audit);

        var result = await controller.Run(CancellationToken.None);

        var payload = PayloadOf(result);
        Assert.False(payload.Success);
        Assert.Contains(
            "disabled by configuration",
            payload.Message,
            StringComparison.OrdinalIgnoreCase);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(AuditActions.Run, entry.Action);
        Assert.False(
            (bool?)PayloadValue(entry.NewValues, "Success") ?? true);
        Assert.Equal(
            "ConfigurationDisabled",
            PayloadString(entry.NewValues, "RejectionReason"));
        Assert.NotNull(PayloadValue(entry.NewValues, "StartedAt"));
        Assert.NotNull(PayloadValue(entry.NewValues, "CompletedAt"));
        Assert.False(_coordinator.IsSeederRunning);
    }

    // ---------------------------------------------------------------
    // Gate 2: the seeder's target device must exist.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhenSeederDeviceMissing_FailsWithMissingDevice()
    {
        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var result = await controller.Run(CancellationToken.None);

        var payload = PayloadOf(result);
        Assert.False(payload.Success);
        Assert.Contains("was not found", payload.Message);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(
            "MissingDevice",
            PayloadString(entry.NewValues, "RejectionReason"));
        Assert.False(_coordinator.IsSeederRunning);
    }

    // ---------------------------------------------------------------
    // Gate 3: fail-fast refusal while another operation holds the lease.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhileSeederLeaseHeldElsewhere_FailsWithConflict()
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

    // ---------------------------------------------------------------
    // Happy path: neutral success message, audit Success=true, gates open.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhenEnabledAndIdle_SucceedsAndAuditsSuccess()
    {
        AddSeederDevice();

        var audit = new CapturingAuditService();
        var controller = CreateController(runtimeEnabled: true, audit);

        var result = await controller.Run(CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);

        var payload = PayloadOf(result);
        Assert.True(payload.Success, payload.Message);
        Assert.Equal("Attendance seeder completed.", payload.Message);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(AuditActions.Run, entry.Action);
        Assert.Equal(
            nameof(AttendanceSeederController),
            entry.EntityName);
        Assert.True(
            (bool?)PayloadValue(entry.NewValues, "Success") ?? false);
        Assert.Null(PayloadString(entry.NewValues, "RejectionReason"));

        // The lease was released: processing and ingestion are open again.
        Assert.False(_coordinator.IsSeederRunning);
        var lease = _coordinator.TryEnterProcessing();
        Assert.NotNull(lease);
        lease!.Dispose();
    }

    // ---------------------------------------------------------------
    // Audit failure must never flip a completed run's reported outcome.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Run_WhenAuditLoggingFails_StillReportsSuccessWithNote()
    {
        AddSeederDevice();

        var audit = new CapturingAuditService
        {
            ThrowOnLog = new InvalidOperationException("audit down"),
        };
        var controller = CreateController(runtimeEnabled: true, audit);

        var result = await controller.Run(CancellationToken.None);

        var payload = PayloadOf(result);
        Assert.True(payload.Success, payload.Message);
        Assert.Contains(
            "[Audit logging failed:", payload.Message,
            StringComparison.Ordinal);

        var entry = Assert.Single(audit.Entries);
        Assert.True(
            (bool?)PayloadValue(entry.NewValues, "Success") ?? false);
        Assert.False(_coordinator.IsSeederRunning);
    }
}
