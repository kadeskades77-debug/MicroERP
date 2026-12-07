namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;

/// <summary>
/// In-process guard so that only one bulk leave-balance generation run
/// (<c>GenerateForYearAsync</c> / <c>GenerateForAllEmployeesAsync</c>)
/// executes at a time within this application instance. Registered as a
/// singleton so every scope (background job, manual trigger, etc.)
/// contends on the same gate - see Application DependencyInjection.
///
/// Design notes:
/// <list type="bullet">
/// <item>The gate is a <see cref="SemaphoreSlim(1,1)"/> acquired with
/// <see cref="SemaphoreSlim.WaitAsync(CancellationToken)"/>; callers queue
/// instead of failing, and cancellation is propagated to waiters.</item>
/// <item>The per-employee entry point (<c>GenerateForEmployeeAsync</c>) does
/// NOT take this gate: it runs inside caller transactions (employee create,
/// hiring, lazy balance lookup) and is protected by the database unique
/// index on (EmployeeId, Year, LeaveType) plus benign duplicate-key race
/// handling instead. This also keeps the bulk paths free of self-deadlock
/// because the bulk cores call the per-employee method directly.</item>
/// <item>This lock coordinates a single backend instance only; it offers no
/// protection across multiple instances (distributed locking is out of
/// scope per approved decision Q11).</item>
/// </list>
/// </summary>
public interface ILeaveBalanceGenerationLock
{
    Task<IDisposable> AcquireAsync(
        CancellationToken cancellationToken = default);
}

public sealed class LeaveBalanceGenerationLock
    : ILeaveBalanceGenerationLock
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IDisposable> AcquireAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        return new Releaser(_gate);
    }

    private sealed class Releaser : IDisposable
    {
        private SemaphoreSlim? _gate;

        internal Releaser(SemaphoreSlim gate)
        {
            _gate = gate;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _gate, null)?.Release();
        }
    }
}
