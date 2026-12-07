namespace MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;

// Q7 (Agent 2): daily balance-lifecycle entry point for the carry-forward
// feature — the ONLY service the background job calls for Q7.
public interface ILeaveCarryForwardMaintenanceService
{
    // Job facade: one call per daily tick — pending-row generation
    // (ruling 9/10 timing guard) followed by the expiry pass (ruling 5,
    // the single expiry mutator). Uses UTC today internally.
    Task RunDailyMaintenanceAsync(
        CancellationToken cancellationToken = default);

    // Eligibility caller (ruling 9): for every active employee whose
    // source-year Annual balance has RemainingDays > 0, ensure a Pending
    // carry-forward row exists via ILeaveCarryForwardGenerator
    // (idempotent; eligibleDays == 0 skips). Returns the number of
    // eligible employees processed (already-existing rows are re-ensured,
    // never duplicated).
    // Timing guard (ruling 10): when `today` is outside
    // [January 1, June 30] of the target year the pass is skipped
    // entirely — no generation, no throw.
    Task<int> GeneratePendingCarryForwardsAsync(
        DateOnly today,
        CancellationToken cancellationToken = default);

    // The ONE expiry mutator (ruling 5): lapses Pending rows past their
    // ValidTo to Expired (ExpiredOn stamped, ExpiredDays untouched — no
    // days were ever granted on a pending row) and expires the remaining
    // days of lapsed Approved rows into ExpiredDays. Returns rows touched.
    // Idempotent — re-runs leave already-expired rows untouched.
    Task<int> RunExpiryPassAsync(
        DateOnly today,
        CancellationToken cancellationToken = default);
}
