using MicroERP.Application;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Fail-fast in-process coordination facts: contention never blocks, the
// seeder's own flow is re-entrant (no self-deadlock), the seeder flag drives
// the ingestion gate, and leases are safe to dispose more than once.
// Task.Run models a foreign request flow: AsyncLocal writes performed inside
// the child flow never leak back into the test flow, while the volatile
// flag and the semaphore are shared across flows by design.
public sealed class AttendanceOperationCoordinatorTests
{
    private sealed class Captured
    {
        public IDisposable? Lease { get; init; }
    }

    private static Captured AcquireInForeignFlow(
        IAttendanceOperationCoordinator coordinator,
        Func<IAttendanceOperationCoordinator, IDisposable?> acquire) =>
        // Only valid while the test flow holds no re-entrancy marker: the
        // child inherits the (clean) test-flow context and can therefore
        // only succeed by taking the semaphore.
        new()
        {
            Lease = Task.Run(() => acquire(coordinator))
                .GetAwaiter().GetResult()
        };

    // Schedules a foreign attempt whose execution context is captured at
    // Task.Run time — i.e. BEFORE the caller acquires anything — so the
    // attempt can never observe the caller's later AsyncLocal marker. The
    // attempt blocks on the returned gate until the caller has acquired,
    // then runs: a genuine other-request contention check with no
    // dependence on flow-suppression semantics.
    private sealed record PendingForeign(
        Task<IDisposable?> Attempt,
        ManualResetEventSlim Ready);

    private static PendingForeign ScheduleForeignAttempt(
        IAttendanceOperationCoordinator coordinator,
        Func<IAttendanceOperationCoordinator, IDisposable?> acquire)
    {
        var ready = new ManualResetEventSlim(false);

        var attempt = Task.Run(() =>
        {
            ready.Wait();
            return acquire(coordinator);
        });

        return new PendingForeign(attempt, ready);
    }

    // ---------------------------------------------------------------
    // Acquire / release / flag semantics.
    // ---------------------------------------------------------------

    [Fact]
    public void SeederAcquire_SetsFlagBlocksForeignProcessing_AndReleases()
    {
        var coordinator = new AttendanceOperationCoordinator();

        // Schedule the foreign attempt first so its context is captured
        // while no marker exists; it only executes once we signal.
        var foreign = ScheduleForeignAttempt(
            coordinator, c => c.TryEnterProcessing());

        var lease = coordinator.TryEnterSeeder();

        Assert.NotNull(lease);
        Assert.True(coordinator.IsSeederRunning);

        foreign.Ready.Set();
        Assert.Null(foreign.Attempt.GetAwaiter().GetResult());

        lease!.Dispose();

        Assert.False(coordinator.IsSeederRunning);

        var afterRelease = AcquireInForeignFlow(
            coordinator, c => c.TryEnterProcessing());
        Assert.NotNull(afterRelease.Lease);
        afterRelease.Lease!.Dispose();
    }

    [Fact]
    public void ProcessingLease_BlocksSeederAndProcessing_UntilDisposed()
    {
        var coordinator = new AttendanceOperationCoordinator();

        var foreign = AcquireInForeignFlow(
            coordinator, c => c.TryEnterProcessing());
        Assert.NotNull(foreign.Lease);
        Assert.False(coordinator.IsSeederRunning);

        Assert.Null(coordinator.TryEnterSeeder());
        Assert.Null(
            AcquireInForeignFlow(
                coordinator, c => c.TryEnterProcessing()).Lease);

        foreign.Lease!.Dispose();

        var lease = coordinator.TryEnterSeeder();
        Assert.NotNull(lease);
        Assert.True(coordinator.IsSeederRunning);
        lease!.Dispose();
        Assert.False(coordinator.IsSeederRunning);
    }

    // ---------------------------------------------------------------
    // Re-entrancy: the seeder's own nested processing call must not
    // self-deadlock, and its dispose must not free the outer lease.
    // ---------------------------------------------------------------

    [Fact]
    public void SeederFlow_NestedProcessingIsReentrant_DisposeKeepsOuterLease()
    {
        var coordinator = new AttendanceOperationCoordinator();

        // Context captured before any marker exists: this attempt proves
        // the SEMAPHORE is still held after the nested dispose.
        var foreign = ScheduleForeignAttempt(
            coordinator, c => c.TryEnterProcessing());

        var seederLease = coordinator.TryEnterSeeder();
        Assert.NotNull(seederLease);
        Assert.True(coordinator.IsSeederRunning);

        var nested = coordinator.TryEnterProcessing();
        Assert.NotNull(nested);

        nested!.Dispose();

        // The nested dispose must NOT release the outer seeder lease.
        Assert.True(coordinator.IsSeederRunning);

        foreign.Ready.Set();
        Assert.Null(foreign.Attempt.GetAwaiter().GetResult());

        seederLease!.Dispose();

        Assert.False(coordinator.IsSeederRunning);

        var after = coordinator.TryEnterProcessing();
        Assert.NotNull(after);
        after!.Dispose();
    }

    [Fact]
    public void ReentrantLease_DisposeTwice_IsNoOp()
    {
        var coordinator = new AttendanceOperationCoordinator();

        var seederLease = coordinator.TryEnterSeeder();
        Assert.NotNull(seederLease);

        var nested = coordinator.TryEnterProcessing();
        Assert.NotNull(nested);

        nested!.Dispose();
        nested.Dispose();

        Assert.True(coordinator.IsSeederRunning);

        seederLease!.Dispose();
        seederLease.Dispose();

        Assert.False(coordinator.IsSeederRunning);

        var next = coordinator.TryEnterProcessing();
        Assert.NotNull(next);
        next!.Dispose();
    }

    // ---------------------------------------------------------------
    // The flag is what gates receipt ingestion while the seeder runs.
    // ---------------------------------------------------------------

    [Fact]
    public async Task ReceiveAsync_WhileSeederLeaseHeld_IsRejected()
    {
        var dbName = $"selfservice-receivegate-{Guid.NewGuid()}";

        await using var provider = BuildProvider(dbName);
        var coordinator =
            provider.GetRequiredService<IAttendanceOperationCoordinator>();

        using (var setup = CreateContext(dbName))
        {
            setup.AttendanceDevices.Add(new AttendanceDevice
            {
                Id = 1,
                Name = "Gate Device",
                DeviceCode = "GATE-1",
                IsActiveDevice = true,
            });
            setup.SaveChanges();
        }

        using var receiveContext = CreateContext(dbName);
        var service = new AttendanceLogService(
            receiveContext, coordinator);

        var dto = new CreateAttendanceLogDto
        {
            AttendanceDeviceId = 1,
            DeviceEmployeeId = "77",
            LogTime = DateTime.Today.AddHours(8),
        };

        // Idle: the gate is open, so ingestion proceeds into its own
        // validation path (this device has no mapping, so it fails there
        // instead of at the seeder gate).
        var idle = await service.ReceiveAsync(dto);
        Assert.False(idle.Success);
        Assert.Contains("mapping", idle.Message, StringComparison.OrdinalIgnoreCase);

        var seederLease = AcquireInForeignFlow(
            coordinator, c => c.TryEnterSeeder());
        Assert.NotNull(seederLease.Lease);
        Assert.True(coordinator.IsSeederRunning);

        var blocked = await service.ReceiveAsync(dto);
        Assert.False(blocked.Success);
        Assert.Contains(
            "seeder", blocked.Message, StringComparison.OrdinalIgnoreCase);

        seederLease.Lease!.Dispose();
        Assert.False(coordinator.IsSeederRunning);

        var afterRelease = await service.ReceiveAsync(dto);
        Assert.False(afterRelease.Success);
        Assert.Contains(
            "mapping", afterRelease.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------
    // Shared harness.
    // ---------------------------------------------------------------

    private static ServiceProvider BuildProvider(string dbName)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddApplication();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(dbName));
        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());
        services.AddSingleton<IAttendanceOperationCoordinator>(
            new AttendanceOperationCoordinator());

        return services.BuildServiceProvider();
    }

    private static ApplicationDbContext CreateContext(string dbName) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options);
}
