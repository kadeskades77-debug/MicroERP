using MicroERP.Application.Common.Interfaces;

namespace MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;

/// <summary>
/// In-process, fail-fast coordinator shared by the runtime attendance
/// seeder, every <c>ProcessPendingLogsAsync</c> entry point, and the
/// attendance-log ingestion gate. Registered as a singleton so all scopes
/// contend on the same gate.
///
/// Design notes:
/// <list type="bullet">
/// <item>The gate is a <see cref="SemaphoreSlim(1,1)"/> acquired with a
/// zero timeout. Contention never blocks, so no deadlock is possible.</item>
/// <item><see cref="TryEnterSeeder"/> records a flow marker in an
/// <c>AsyncLocal</c> so the seeder's own nested call into the processor
/// (which happens while the seeder lease is held) is re-entrant instead of
/// self-deadlocking. The marker is set synchronously, inside the caller's
/// async flow, and therefore propagates only into that flow's awaited
/// children — never into other requests.</item>
/// <item>This lock coordinates a single backend instance only; it offers
/// no protection across multiple instances.</item>
/// </list>
/// </summary>
public sealed class AttendanceOperationCoordinator
    : IAttendanceOperationCoordinator
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly AsyncLocal<Lease?> _currentFlow = new();

    private volatile bool _seederRunning;

    public bool IsSeederRunning => _seederRunning;

    public IDisposable? TryEnterSeeder()
    {
        if (_currentFlow.Value is not null)
        {
            return new Lease(this, isSeeder: true, reentrant: true);
        }

        if (!_gate.Wait(0))
        {
            return null;
        }

        _seederRunning = true;

        var lease = new Lease(this, isSeeder: true, reentrant: false);
        _currentFlow.Value = lease;

        return lease;
    }

    public IDisposable? TryEnterProcessing()
    {
        if (_currentFlow.Value is not null)
        {
            return new Lease(this, isSeeder: false, reentrant: true);
        }

        if (!_gate.Wait(0))
        {
            return null;
        }

        return new Lease(this, isSeeder: false, reentrant: false);
    }

    private void Release(Lease lease)
    {
        if (lease.Reentrant)
        {
            return;
        }

        if (Interlocked.Exchange(ref lease._released, 1) == 1)
        {
            return;
        }

        if (lease.IsSeeder)
        {
            _currentFlow.Value = null;
            _seederRunning = false;
        }

        _gate.Release();
    }

    private sealed class Lease : IDisposable
    {
        private readonly AttendanceOperationCoordinator _owner;

        internal int _released;

        internal Lease(
            AttendanceOperationCoordinator owner,
            bool isSeeder,
            bool reentrant)
        {
            _owner = owner;
            IsSeeder = isSeeder;
            Reentrant = reentrant;
        }

        internal bool IsSeeder { get; }

        internal bool Reentrant { get; }

        public void Dispose() => _owner.Release(this);
    }
}
