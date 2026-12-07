using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;

public class LeaveCarryForwardMaintenanceService
    : ILeaveCarryForwardMaintenanceService
{
    private readonly IApplicationDbContext _context;

    private readonly ILeaveCarryForwardGenerator _generator;

    private readonly ILogger<LeaveCarryForwardMaintenanceService> _logger;

    public LeaveCarryForwardMaintenanceService(
        IApplicationDbContext context,
        ILeaveCarryForwardGenerator generator,
        ILogger<LeaveCarryForwardMaintenanceService> logger)
    {
        _context = context;
        _generator = generator;
        _logger = logger;
    }


    // Q7 (Agent 2): thin daily entry for YearlyLeaveBalanceJob — the two
    // passes are independent; one failing must never block the other, and
    // both are idempotent so the next daily tick recovers anything the
    // failed run left behind.
    public async Task RunDailyMaintenanceAsync(
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(
            DateTime.UtcNow.Date);

        try
        {
            await GeneratePendingCarryForwardsAsync(
                today,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Q7 carry-forward pending generation failed.");
        }

        try
        {
            await RunExpiryPassAsync(
                today,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Q7 carry-forward expiry pass failed.");
        }
    }


    // Ruling 9 eligibility caller + ruling 10 timing guard.
    // eligibleDays = source-year Annual RemainingDays (int whole days,
    // Q7-6 — EmployeeLeaveBalance columns are int, so a fractional value
    // cannot occur and no rounding is ever applied).
    public async Task<int> GeneratePendingCarryForwardsAsync(
        DateOnly today,
        CancellationToken cancellationToken = default)
    {
        var targetYear = today.Year;

        var sourceYear = targetYear - 1;

        var validFrom = new DateOnly(targetYear, 1, 1);

        var validTo = new DateOnly(targetYear, 6, 30);


        // Ruling 10: no early generation — the pass runs only inside the
        // fixed validity window (Jan 1 .. Jun 30 inclusive of both ends).
        // Outside the window the job silently skips; it never throws.
        if (today < validFrom || today > validTo)
            return 0;


        var employeeIds = await _context.Employees
            .Where(x => x.IsActive)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);


        var ensured = 0;

        foreach (var employeeId in employeeIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var balance = await _context.EmployeeLeaveBalances
                    .FirstOrDefaultAsync(
                        x =>
                            x.EmployeeId == employeeId &&
                            x.Year == sourceYear &&
                            x.LeaveType == LeaveType.Annual,
                        cancellationToken);


                // Ruling 9: only RemainingDays > 0 qualifies (0 and
                // negative both skip — EnsurePendingAsync also skips 0).
                var eligibleDays =
                    balance != null && balance.RemainingDays > 0
                        ? balance.RemainingDays
                        : 0;

                if (eligibleDays <= 0)
                    continue;


                await _generator.EnsurePendingAsync(
                    employeeId,
                    LeaveType.Annual,
                    sourceYear,
                    eligibleDays,
                    validFrom,
                    validTo,
                    cancellationToken);

                ensured++;
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Q14 pattern: one failing employee must not abort the
                // pass — the next daily run re-attempts idempotently.
                _logger.LogError(
                    ex,
                    "Q7 carry-forward generation failed for employee {EmployeeId}.",
                    employeeId);
            }
        }

        return ensured;
    }


    // Ruling 5: the ONE mutator of carry-forward expiry state. Phase 2a
    // endpoints stay read-only with respect to expiry — every status →
    // Expired transition happens here.
    //
    // Contract readings:
    // - Pending lapse (today > ValidTo): Status → Expired + ExpiredOn
    //   stamped; ExpiredDays stays 0 — a pending row never granted days
    //   (the ExpiredOn column exists for pending lapse; ExpiredDays
    //   accounts approved days only).
    // - Approved lapse (today > ValidTo, i.e. from Jul 1 of the target
    //   year — ValidTo is inclusive): the approved-but-unconsumed
    //   remainder is accrued into ExpiredDays
    //   (remaining = max(0, ApprovedDays - ConsumedDays - ExpiredDays)),
    //   Status → Expired, ExpiredOn stamped. Fully-consumed rows flip
    //   status with a zero-day accrual.
    // - Rejected/Expired rows are never touched (idempotent re-runs).
    public async Task<int> RunExpiryPassAsync(
        DateOnly today,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var touched = 0;


        var lapsedPending = await _context.EmployeeLeaveCarryForwards
            .Where(x =>
                x.Status == CarryForwardStatus.Pending &&
                x.ValidTo < today)
            .ToListAsync(cancellationToken);

        foreach (var row in lapsedPending)
        {
            row.Status = CarryForwardStatus.Expired;

            row.ExpiredOn = now;

            touched++;
        }


        var lapsedApproved = await _context.EmployeeLeaveCarryForwards
            .Where(x =>
                x.Status == CarryForwardStatus.Approved &&
                x.ValidTo < today)
            .ToListAsync(cancellationToken);

        foreach (var row in lapsedApproved)
        {
            var remaining = Math.Max(
                0,
                (row.ApprovedDays ?? 0) -
                row.ConsumedDays -
                row.ExpiredDays);

            row.ExpiredDays += remaining;

            row.Status = CarryForwardStatus.Expired;

            row.ExpiredOn = now;

            touched++;
        }


        if (touched > 0)
            await _context.SaveChangesAsync(cancellationToken);

        return touched;
    }
}
