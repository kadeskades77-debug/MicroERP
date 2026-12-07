using MicroERP.Domin.Entities.EmployeeLeaves;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;

// Q7 (Agent 2, ruling 2): SOLE writer of
// EmployeeLeaveConsumptionAllocation — no other production code may
// create allocation rows.
public interface ILeaveConsumptionAllocationService
{
    // Records how an approved Annual leave's per-year day buckets were
    // covered: at most one Balance allocation (CarryForwardId == NULL)
    // plus one CarryForward allocation per consumed carry-forward row,
    // per (EmployeeLeaveId, LeaveConsumptionSource, Year, CarryForwardId).
    // Split order is Q7-2 Carry-Forward First: valid approved carry-forward
    // days are consumed before the current year's entitlement.
    // Increments EmployeeLeaveCarryForward.ConsumedDays for the
    // carry-forward share only. Does not touch EmployeeLeaveBalance.
    //
    // Returns ONE entry per requested bucket, in request order: the number
    // of days of that bucket that came from the CURRENT-YEAR balance and
    // must therefore be charged to EmployeeLeaveBalance.UsedDays by the
    // caller. Carried-forward days are never part of this figure — charging
    // them to UsedDays would debit entitlement they were never part of
    // (double-counting against TotalDays, which Q7-3 forbids changing).
    // Buckets fully covered by carry-forward return 0. A bucket that was
    // already allocated returns the Balance allocation already recorded for
    // it (idempotent re-run), never a re-derived figure.
    Task<IReadOnlyList<(int Year, int Days)>> AllocateAnnualLeaveAsync(
        EmployeeLeave leave,
        IReadOnlyList<(int Year, int Days)> annualDaysByYear,
        CancellationToken cancellationToken = default);
}
