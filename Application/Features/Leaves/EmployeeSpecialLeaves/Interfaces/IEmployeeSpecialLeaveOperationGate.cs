namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

/// <summary>
/// In-process, per-employee operation gate for Special Leave create/cancel
/// operations (Q6). Registered as a singleton so every scope contends on
/// the same gate.
///
/// Design notes:
/// <list type="bullet">
/// <item>One <see cref="SemaphoreSlim(1,1)"/> per employee id; acquisition
/// waits up to a bounded timeout and returns <c>null</c> on contention
/// (the service converts that into a Failure result), so a stuck holder
/// can never wedge callers forever.</item>
/// <item>Callers never nest acquisitions (create/cancel do not invoke each
/// other), so no deadlock is possible without re-entrancy support.</item>
/// <item>This gate coordinates a single backend instance only; it offers
/// no protection across multiple instances.</item>
/// </list>
/// </summary>
public interface IEmployeeSpecialLeaveOperationGate
{
    /// <summary>
    /// Tries to acquire the exclusive lease for the given employee's
    /// Special Leave operation, waiting up to the configured timeout.
    /// Returns <c>null</c> when the lease is not acquired in time.
    /// Dispose the returned lease exactly once to release it.
    /// </summary>
    Task<IDisposable?> TryEnterAsync(
        int employeeId,
        CancellationToken cancellationToken = default);
}
