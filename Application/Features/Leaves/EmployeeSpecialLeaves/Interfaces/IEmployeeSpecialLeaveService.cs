using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

public interface IEmployeeSpecialLeaveService
{
    /// <summary>
    /// Creates (grants) a special leave atomically: balance changes, the
    /// special-leave row and its operation snapshot commit inside one
    /// database transaction (Q5); conflicting operations for the same
    /// employee are serialized by an in-process employee-level gate (Q6);
    /// an optimistic concurrency token on <c>EmployeeLeaveBalance.UsedDays</c>
    /// rejects stale balance writes (Q6).
    ///
    /// SHARED CONTRACT FOR AGENT 4 — <paramref name="idempotencyKey"/> is
    /// the persisted operation key (Q7 Option B). It is stored in
    /// <c>EmployeeSpecialLeaveOperationSnapshot.OperationCorrelationReference</c>
    /// and a duplicate submission with the same key returns the persisted
    /// original result without repeating any balance effect. Wire the HTTP
    /// <c>Idempotency-Key</c> header to this parameter BY NAME —
    /// <c>idempotencyKey: ...</c> — because the parameter is intentionally
    /// placed AFTER <paramref name="cancellationToken"/> so the existing
    /// positional call in the forbidden
    /// <c>EmployeeSpecialLeavesController</c> keeps compiling unchanged.
    /// Null/empty means "no idempotency key" (legacy behavior).
    /// </summary>
    Task<Result<SpecialLeaveDto>> CreateAsync(
       int employeeId,
       string userId,
       CreateSpecialLeaveDto dto,
       CancellationToken cancellationToken = default,
       string? idempotencyKey = null);

    /// <summary>
    /// Cancels an approved special leave atomically (Q5/Q6) under the
    /// employee-level gate. Duplicate submissions cannot repeat balance
    /// effects: the second call is rejected by state validation
    /// ("Only approved requests can be cancelled") before any balance
    /// write — the approved Option B safeguard (no key field exists for
    /// cancel without a schema change).
    /// </summary>
    Task<Result<SpecialLeaveDto>> CancelAsync(int id, string userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Q11/Q12 (Agent 3) + D3 (Window 4): edits ONLY the StartDate of an
    /// approved special leave that has NOT started yet (editing on/after
    /// StartDate is prohibited). Duration (TotalDays) stays fixed and
    /// EndDate is recalculated as <c>StartDate + TotalDays - 1</c>
    /// (inclusive). D3 reverses the previous balance effect from the
    /// operation snapshot (Q3/Q4 exact recorded values, provenance-scoped
    /// cancellations) and re-applies the new window's effect — including
    /// D1 overlap cancellation — replacing the snapshot children
    /// atomically in the same transaction (two saves, one commit; a
    /// failure before commit rolls back the whole reverse-and-reapply).
    /// The flow mirrors <see cref="CancelAsync"/>: projection-only read,
    /// the employee-level gate, one database transaction, a fresh tracked
    /// load, ordered validations, commit — with the same
    /// concurrency-failure message on <c>DbUpdateConcurrencyException</c>.
    ///
    /// SHARED CONTRACT FOR AGENT 4 — exact failure messages, in validation
    /// order (map to HTTP statuses per Q15):
    /// 1. "Special leave not found"
    /// 2. "Only approved requests can be edited"
    /// 3. "Special leave cannot be edited on or after its start date."
    /// 4. "The new start date must be in the future."
    /// 5. "This special leave has no recorded operation snapshot and cannot be edited safely. Cancel it and create a new request instead."
    /// 6. "Employee already has another special leave during this period."
    /// Gate contention reuses "Another special leave operation for this employee is in progress. Please retry.";
    /// concurrency reuses "The leave balance was modified by another operation. Please retry."
    ///
    /// No idempotency key (a retried edit reverses the persisted snapshot
    /// first, so repeats never stack cumulative deductions — D3.8), no
    /// notification (not required by any decision); audit runs
    /// post-commit (Q5/D2) and includes the previous StartDate (D3.7).
    /// </summary>
    Task<Result<SpecialLeaveDto>> UpdateAsync(int id, string userId,
        UpdateSpecialLeaveDto dto,
        CancellationToken cancellationToken = default);
}
