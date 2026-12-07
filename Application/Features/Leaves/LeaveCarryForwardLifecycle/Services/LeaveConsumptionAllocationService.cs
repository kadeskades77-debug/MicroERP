using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;

// Q7 (Agent 2, ruling 2): the SOLE writer of
// EmployeeLeaveConsumptionAllocation. Called from the leave-approval
// Annual balance path BEFORE the UsedDays arithmetic runs.
//
// Split order = Q7-2 "Carry-Forward First": (1) consume valid
// carry-forward days first, (2) consume the current year's annual
// balance only after the carry-forward share is exhausted (approved
// example: entitlement 30 + carry-forward 5, leave 8 -> 5 from
// carry-forward, 3 from the 2027 balance). With no consumable
// carry-forward the whole bucket is a Balance allocation, which is
// exactly the pre-Q7 behavior for non-CF scenarios.
public class LeaveConsumptionAllocationService
    : ILeaveConsumptionAllocationService
{
    private readonly IApplicationDbContext _context;

    public LeaveConsumptionAllocationService(
        IApplicationDbContext context)
    {
        _context = context;
    }


    public async Task<IReadOnlyList<(int Year, int Days)>> AllocateAnnualLeaveAsync(
        EmployeeLeave leave,
        IReadOnlyList<(int Year, int Days)> annualDaysByYear,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leave);

        ArgumentNullException.ThrowIfNull(annualDaysByYear);


        var today = DateOnly.FromDateTime(
            DateTime.UtcNow.Date);

        var touched = false;

        // Balance share per requested bucket — what the caller must charge
        // to EmployeeLeaveBalance.UsedDays (carry-forward days excluded).
        var balanceCharges =
            new List<(int Year, int Days)>();


        foreach (var (year, days) in annualDaysByYear)
        {
            // Q7-6 whole days only: the model is int end-to-end, so no
            // fractional value can arrive here. Negative counts are
            // rejected outright — no rounding is ever invented.
            if (days < 0)
                throw new ArgumentException(
                    "Consumed days cannot be negative.",
                    nameof(annualDaysByYear));

            if (days == 0)
            {
                balanceCharges.Add((year, 0));

                continue;
            }


            // Idempotency + invariant: a (leave, year) bucket that was
            // already allocated is never allocated again, which also
            // service-side enforces "at most one Balance allocation per
            // leave per year" (the SQL unique index treats the NULL
            // CarryForwardId of Balance rows as distinct).
            var alreadyAllocated = await _context
                .EmployeeLeaveConsumptionAllocations
                .AnyAsync(
                    x =>
                        x.EmployeeLeaveId == leave.Id &&
                        x.Year == year,
                    cancellationToken);

            if (alreadyAllocated)
            {
                // Re-run: report the balance share already recorded so the
                // caller's charge matches the allocations instead of
                // re-deriving it (0 when the bucket was carry-forward only).
                var recordedBalanceDays = await _context
                    .EmployeeLeaveConsumptionAllocations
                    .Where(x =>
                        x.EmployeeLeaveId == leave.Id &&
                        x.Year == year &&
                        x.LeaveConsumptionSource ==
                            LeaveConsumptionSource.Balance)
                    .SumAsync(
                        x => (int?)x.Days,
                        cancellationToken) ?? 0;

                balanceCharges.Add((year, recordedBalanceDays));

                continue;
            }


            // Carried-forward entitlement: only Approved rows inside
            // their validity window are consumable AT THE APPROVAL
            // INSTANT (ruling 2), and carry-forward exists for Annual
            // Leave only (standing rule).
            var carryForwards = leave.LeaveType == LeaveType.Annual
                ? await _context.EmployeeLeaveCarryForwards
                    .Where(x =>
                        x.EmployeeId == leave.EmployeeId &&
                        x.LeaveType == LeaveType.Annual &&
                        x.Status == CarryForwardStatus.Approved &&
                        x.ValidFrom.Year == year &&
                        x.ValidFrom <= today &&
                        x.ValidTo >= today)
                    .OrderBy(x => x.Id)
                    .ToListAsync(cancellationToken)
                : new List<EmployeeLeaveCarryForward>();


            // Q7-2 Carry-Forward First: consume the carry-forward share
            // first (oldest approved row first), then whatever remains
            // falls to the current year's entitlement. The balance side
            // is deliberately NOT capped here — the pre-Q7 overdraw
            // behavior (bucket larger than the remaining entitlement)
            // is preserved verbatim.
            var carryForwardPlan =
                new List<(EmployeeLeaveCarryForward Row, int Days)>();

            var uncovered = days;

            foreach (var carryForward in carryForwards)
            {
                if (uncovered <= 0)
                    break;

                var available = Math.Min(
                    uncovered,
                    carryForward.RemainingDays);

                if (available <= 0)
                    continue;

                carryForwardPlan.Add((carryForward, available));

                uncovered -= available;
            }


            var carryForwardTaken =
                carryForwardPlan.Sum(x => x.Days);

            var balancePortion = days - carryForwardTaken;

            balanceCharges.Add((year, balancePortion));

            if (balancePortion > 0)
            {
                _context.EmployeeLeaveConsumptionAllocations.Add(
                    new EmployeeLeaveConsumptionAllocation
                    {
                        EmployeeLeaveId = leave.Id,

                        EmployeeId = leave.EmployeeId,

                        LeaveConsumptionSource =
                            LeaveConsumptionSource.Balance,

                        Year = year,

                        // NULL iff Source == Balance (ruling 2).
                        CarryForwardId = null,

                        Days = balancePortion
                    });

                touched = true;
            }


            foreach (var (carryForward, carryForwardDays) in
                     carryForwardPlan)
            {
                _context.EmployeeLeaveConsumptionAllocations.Add(
                    new EmployeeLeaveConsumptionAllocation
                    {
                        EmployeeLeaveId = leave.Id,

                        EmployeeId = leave.EmployeeId,

                        LeaveConsumptionSource =
                            LeaveConsumptionSource.CarryForward,

                        Year = year,

                        CarryForwardId = carryForward.Id,

                        Days = carryForwardDays
                    });

                // Only the carry-forward covered days are charged to the
                // carry-forward row — never the balance share.
                carryForward.ConsumedDays += carryForwardDays;

                touched = true;
            }
        }


        if (touched)
            await _context.SaveChangesAsync(cancellationToken);

        return balanceCharges;
    }
}
