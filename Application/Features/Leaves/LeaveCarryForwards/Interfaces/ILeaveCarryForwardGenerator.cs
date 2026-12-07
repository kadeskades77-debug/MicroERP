using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;

public interface ILeaveCarryForwardGenerator
{
    // Q7 (Agent 1): idempotent pending-row ensure per
    // (Employee, SourceYear, LeaveType) — a duplicate-key race with a
    // concurrent writer is absorbed as success, never surfaced.
    Task EnsurePendingAsync(
        int employeeId,
        LeaveType leaveType,
        int sourceYear,
        int eligibleDays,
        DateOnly validFrom,
        DateOnly validTo,
        CancellationToken cancellationToken = default);
}
