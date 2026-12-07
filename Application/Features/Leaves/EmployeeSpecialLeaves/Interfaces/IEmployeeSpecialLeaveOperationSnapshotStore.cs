using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;

/// <summary>
/// Persists the per-Special-Leave operation snapshot backing decisions
/// Q1 (operation snapshot), Q2 (cancellation provenance), Q3/Q4
/// (snapshot-based reversal and exact re-deduction) and Q14 (original
/// per-day leave-type distribution).
/// Implementations only mutate the EF change tracker; they never call
/// SaveChanges. The calling service's existing SaveChangesAsync must
/// persist snapshot rows together with the balance/status changes of the
/// same operation, so a single database operation holds both the effect
/// and its provenance.
/// </summary>
public interface IEmployeeSpecialLeaveOperationSnapshotStore
{
    /// <summary>
    /// Records the create/apply snapshot: original overlapping regular-leave
    /// days with their per-leave-type consumption, the balance amounts
    /// actually restored per leave type at apply time, and any cancellation
    /// provenance rows for this operation. Cancellation rows are populated
    /// by the applying service itself when it cancels eligible overlapping
    /// regular leaves as part of the apply (D1/Q2); effects appended after
    /// the apply use <see cref="RecordCancellationEffectAsync"/>.
    /// Throws if a snapshot was already recorded for the operation.
    /// </summary>
    Task RecordApplyAsync(
        SpecialLeaveOperationSnapshotDto snapshot,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the full snapshot (overlaps, balance impacts, cancellation
    /// effects) for a Special Leave operation, or null when none exists
    /// (legacy rows created before the snapshot mechanism).
    /// </summary>
    Task<SpecialLeaveOperationSnapshotDto?> GetAsync(
        int specialLeaveId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends a cancellation effect to the originating operation's snapshot:
    /// the exact Regular Leave record, its status before the operation
    /// cancelled it, and the cancellation time (Q2). Reactivation on Special
    /// Leave cancel happens only for effects recorded in that operation's
    /// snapshot (whether written with the apply payload or appended here).
    /// Throws when the operation has no recorded snapshot yet.
    /// </summary>
    Task RecordCancellationEffectAsync(
        int specialLeaveId,
        SpecialLeaveCancellationEffectDto effect,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Window 4 / D3 (StartDate reapplication): replaces the children
    /// (overlaps, balance impacts, cancellation effects) of an EXISTING
    /// operation snapshot with the supplied apply payload. The parent row
    /// keeps its identity, <c>AppliedOn</c> and
    /// <c>OperationCorrelationReference</c> (idempotency replay and the
    /// original apply provenance survive an edit; payload values for those
    /// two fields are ignored). Implementations only mutate the EF change
    /// tracker; they never call SaveChanges — the calling service's
    /// existing SaveChangesAsync persists the replacement together with the
    /// balance/status changes of the same operation. Throws when no
    /// snapshot exists for the operation (a payload must never fabricate
    /// provenance that was never recorded).
    /// </summary>
    Task ReplaceApplyAsync(
        SpecialLeaveOperationSnapshotDto snapshot,
        CancellationToken cancellationToken = default);
}
