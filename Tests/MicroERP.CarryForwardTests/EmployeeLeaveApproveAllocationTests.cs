using MicroERP.Application.Features.Leaves.EmployeeLeaves.Services;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.CarryForwardTests;

/// <summary>
/// Q7 (Agent 2): end-to-end approval integration — the allocator call in
/// EmployeeLeaveService.ApproveAsync (Annual balance path) writes the
/// allocation rows and carry-forward consumption, and UsedDays is charged
/// with the BALANCE share only (Q7-2 Carry-Forward First: carry-forward
/// days must never be double-counted against the current-year
/// entitlement). Non-CF approvals keep the original full-bucket charge.
/// </summary>
public sealed class EmployeeLeaveApproveAllocationTests : IDisposable
{
    private readonly CarryForwardTestHarness _harness = new();

    public void Dispose()
    {
        _harness.Dispose();
    }


    private EmployeeLeaveService BuildService()
    {
        return new EmployeeLeaveService(
            _harness.Context,
            new StubEmployeeLeaveQueries(_harness.Context),
            new StubLeaveBalanceGenerator(),
            new StubFileStorageService(),
            _harness.AuditService,
            new StubNotificationService(),
            new StubNotificationRecipientResolver(),
            new LeaveConsumptionAllocationService(_harness.Context));
    }

    private int SeedAnnualLeave(
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        int annualDays)
    {
        var leave = new EmployeeLeave
        {
            EmployeeId = employeeId,
            LeaveType = LeaveType.Annual,
            StartDate = startDate,
            EndDate = endDate,
            AnnualDays = annualDays,
            TotalDays = annualDays,
            Status = LeaveStatus.Pending
        };

        _harness.Context.EmployeeLeaves.Add(leave);
        _harness.Context.SaveChanges();

        return leave.Id;
    }

    private void SeedBalance(
        int employeeId,
        int year,
        int totalDays,
        int usedDays)
    {
        _harness.Context.EmployeeLeaveBalances.Add(
            new EmployeeLeaveBalance
            {
                EmployeeId = employeeId,
                Year = year,
                LeaveType = LeaveType.Annual,
                TotalDays = totalDays,
                UsedDays = usedDays
            });

        _harness.Context.SaveChanges();
    }


    // Feb 8 (Mon) .. Feb 11 (Thu) 2027 — Friday excluded by the existing
    // day-counting rules → 4 working days in the 2027 bucket.
    private static readonly DateOnly LeaveStart = new(2027, 2, 8);

    private static readonly DateOnly LeaveEnd = new(2027, 2, 11);

    private const int LeaveBucketDays = 4;


    // Consumption fixtures use the approval-instant window's year: the
    // allocator only consumes carry-forward rows whose window contains the
    // REAL UTC today AND whose ValidFrom.Year equals the bucket year
    // (approval-instant validity, ruling 2). Contract-shaped windows
    // (2027-01-01..2027-06-30) are asserted by the generation/expiry
    // lifecycle tests instead.
    private EmployeeLeaveCarryForward SeedConsumableCarryForward(
        int employeeId,
        int approvedDays)
    {
        var row = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(30));

        row.ApprovedDays = approvedDays;
        _harness.Context.SaveChanges();

        return row;
    }


    [Fact]
    public async Task Approve_AnnualLeave_CarryForwardFirst_ConsumesCarryForwardBeforeBalance()
    {
        var employeeId = _harness.SeedEmployee("appr-cf");

        // Current entitlement: 2 days left of the 10-day policy balance.
        SeedBalance(employeeId, 2026, totalDays: 10, usedDays: 8);

        var carryForward = SeedConsumableCarryForward(
            employeeId,
            approvedDays: 5);

        // Dec 14 (Mon) .. Dec 17 (Thu) 2026 — no Friday in range → 4
        // working days. Dated after today so the expired-EndDate approve
        // guard (EndDate < today) does not reject the request.
        var leaveId = SeedAnnualLeave(
            employeeId,
            new DateOnly(2026, 12, 14),
            new DateOnly(2026, 12, 17),
            LeaveBucketDays);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.True(result.Success, result.Message);
        Assert.Equal(LeaveStatus.Approved, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId).Status);

        // Q7-2 Carry-Forward First: all 4 days come from the carry-forward
        // bucket (5 available), so the current-year balance is NOT debited
        // (8 + 0, never 8 + 4 — that would double-count carried-forward
        // days against entitlement Q7-3 forbids changing).
        var balance = _harness.Context.EmployeeLeaveBalances.Single(x =>
            x.EmployeeId == employeeId && x.Year == 2026);
        Assert.Equal(8, balance.UsedDays);

        // A single carry-forward allocation covers the whole bucket; no
        // Balance row exists because the balance share is 0.
        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(
            LeaveConsumptionSource.CarryForward,
            allocations[0].LeaveConsumptionSource);
        Assert.Equal(carryForward.Id, allocations[0].CarryForwardId);
        Assert.Equal(2026, allocations[0].Year);
        Assert.Equal(LeaveBucketDays, allocations[0].Days);
        Assert.Equal(leaveId, allocations[0].EmployeeLeaveId);

        // Carry-forward consumption tracked on the CF row.
        Assert.Equal(
            LeaveBucketDays,
            _harness.Reload(carryForward.Id).ConsumedDays);
    }

    [Fact]
    public async Task Approve_Q72Example_EightDayLeave_FiveCarryForwardThreeBalance()
    {
        // Binding Q7-2 example: entitlement 30 + carry-forward 5, leave 8
        // => 5 days from carry-forward, 3 days from the balance.
        var employeeId = _harness.SeedEmployee("appr-q72");

        SeedBalance(employeeId, 2026, totalDays: 30, usedDays: 0);

        var carryForward = SeedConsumableCarryForward(
            employeeId,
            approvedDays: 5);

        // Dec 13 (Sun) .. Dec 21 (Mon) 2026 — Friday Dec 18 excluded by the
        // existing day-counting rules => exactly 8 working days. Dated
        // after today so the expired-EndDate approve guard does not
        // reject the request.
        var leaveId = SeedAnnualLeave(
            employeeId,
            new DateOnly(2026, 12, 13),
            new DateOnly(2026, 12, 21),
            annualDays: 8);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.True(result.Success, result.Message);

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Equal(2, allocations.Count);

        var carryAllocation = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.CarryForward);
        Assert.Equal(carryForward.Id, carryAllocation.CarryForwardId);
        Assert.Equal(5, carryAllocation.Days);

        var balanceAllocation = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.Balance);
        Assert.Null(balanceAllocation.CarryForwardId);
        Assert.Equal(2026, balanceAllocation.Year);
        Assert.Equal(3, balanceAllocation.Days);

        Assert.Equal(8, carryAllocation.Days + balanceAllocation.Days);

        // The balance is debited with 3 days only (30 -> 27 remaining);
        // TotalDays stays untouched per Q7-3.
        var balance = _harness.Context.EmployeeLeaveBalances.Single(x =>
            x.EmployeeId == employeeId && x.Year == 2026);
        Assert.Equal(30, balance.TotalDays);
        Assert.Equal(3, balance.UsedDays);

        // Carry-forward consumed exactly its covered days.
        Assert.Equal(5, _harness.Reload(carryForward.Id).ConsumedDays);
    }

    [Fact]
    public async Task Approve_WithoutCarryForward_ProducesSingleFullBalanceAllocation()
    {
        var employeeId = _harness.SeedEmployee("appr-plain");

        SeedBalance(employeeId, 2027, totalDays: 21, usedDays: 0);

        var leaveId = SeedAnnualLeave(
            employeeId, LeaveStart, LeaveEnd, LeaveBucketDays);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.True(result.Success, result.Message);

        // Existing UsedDays behavior byte-identical to pre-Q7.
        var balance = _harness.Context.EmployeeLeaveBalances.Single(x =>
            x.EmployeeId == employeeId && x.Year == 2027);
        Assert.Equal(LeaveBucketDays, balance.UsedDays);

        var allocation = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .Single();

        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocation.LeaveConsumptionSource);
        Assert.Null(allocation.CarryForwardId);
        Assert.Equal(LeaveBucketDays, allocation.Days);
    }

    [Fact]
    public async Task Approve_SickLeave_DoesNotWriteAllocations()
    {
        var employeeId = _harness.SeedEmployee("appr-sick");

        _harness.Context.EmployeeLeaveBalances.Add(
            new EmployeeLeaveBalance
            {
                EmployeeId = employeeId,
                Year = 2027,
                LeaveType = LeaveType.Sick,
                TotalDays = 10,
                UsedDays = 0
            });

        var leave = new EmployeeLeave
        {
            EmployeeId = employeeId,
            LeaveType = LeaveType.Sick,
            StartDate = LeaveStart,
            EndDate = LeaveEnd,
            SickDays = LeaveBucketDays,
            TotalDays = LeaveBucketDays,
            Status = LeaveStatus.Pending
        };

        _harness.Context.EmployeeLeaves.Add(leave);
        _harness.Context.SaveChanges();

        var service = BuildService();

        var result = await service.ApproveAsync(leave.Id, "approver-1");

        Assert.True(result.Success, result.Message);

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveConsumptionAllocations.Count());
    }
}
