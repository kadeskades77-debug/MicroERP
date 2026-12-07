using System.Collections.Concurrent;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;

/// <summary>
/// In-process, per-employee gate serializing conflicting Special Leave
/// operations (Q6). Registered as a singleton so every scope contends on
/// the same gate (mirrors <c>AttendanceOperationCoordinator</c>).
///
/// Design notes:
/// <list type="bullet">
/// <item>One <see cref="SemaphoreSlim(1,1)"/> per employee id stored in a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/>; the dictionary grows
/// with distinct employee ids and is never trimmed (bounded by the
/// employee count of the deployment).</item>
/// <item>Acquisition waits up to <c>acquireTimeout</c> (default 10 s,
/// configurable for tests) and returns <c>null</c> on timeout instead of
/// waiting forever.</item>
/// <item>Single backend instance only; multi-instance deployments need a
/// distributed lock (not in scope for this window).</item>
/// </list>
/// </summary>
public sealed class EmployeeSpecialLeaveOperationGate
    : IEmployeeSpecialLeaveOperationGate
{
    private static readonly TimeSpan DefaultAcquireTimeout =
        TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<int, SemaphoreSlim> _gates =
        new();

    private readonly TimeSpan _acquireTimeout;

    public EmployeeSpecialLeaveOperationGate()
        : this(DefaultAcquireTimeout)
    {
    }

    public EmployeeSpecialLeaveOperationGate(TimeSpan acquireTimeout)
    {
        if (acquireTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(acquireTimeout),
                "Acquire timeout must be positive.");
        }

        _acquireTimeout = acquireTimeout;
    }

    public async Task<IDisposable?> TryEnterAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var semaphore = _gates.GetOrAdd(
            employeeId,
            _ => new SemaphoreSlim(1, 1));

        if (!await semaphore.WaitAsync(
                _acquireTimeout,
                cancellationToken))
        {
            return null;
        }

        return new Lease(semaphore);
    }

    private sealed class Lease : IDisposable
    {
        private SemaphoreSlim? _semaphore;

        internal Lease(SemaphoreSlim semaphore)
        {
            _semaphore = semaphore;
        }

        public void Dispose()
        {
            var semaphore = Interlocked.Exchange(
                ref _semaphore,
                null);

            semaphore?.Release();
        }
    }
}
