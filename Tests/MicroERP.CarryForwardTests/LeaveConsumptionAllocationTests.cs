using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.CarryForwardTests;

/// <summary>
/// Q7 (Agent 2, ruling 2): allocation rules of the SOLE writer of
/// EmployeeLeaveConsumptionAllocation — Balance vs CarryForward rows,
/// NULL CarryForwardId iff Source == Balance, at most one Balance
/// allocation per leave per year, approval-instant validity, whole days,
/// and the binding Q7-2 Carry-Forward First split order.
/// </summary>
public sealed class LeaveConsumptionAllocationTests : IDisposable
{
    private readonly CarryForwardTestHarness _harness = new();

    private readonly LeaveConsumptionAllocationService _allocator;

    public LeaveConsumptionAllocationTests()
    {
        _allocator = new LeaveConsumptionAllocationService(
            _harness.Context);
    }

    public void Dispose()
    {
        _harness.Dispose();
    }


    private EmployeeLeave LoadLeave(int leaveId)
    {
        return _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
    }

    private (int EmployeeId, int LeaveId) SeedLeave(
        int balanceTotalDays,
        int balanceUsedDays,
        LeaveType leaveType = LeaveType.Annual,
        int leaveYear = 2027)
    {
        var employeeId = _harness.SeedEmployee($"alloc-{Guid.NewGuid():N}");

        _harness.Context.EmployeeLeaveBalances.Add(
            new EmployeeLeaveBalance
            {
                EmployeeId = employeeId,
                Year = leaveYear,
                LeaveType = LeaveType.Annual,
                TotalDays = balanceTotalDays,
                UsedDays = balanceUsedDays
            });

        var leave = new EmployeeLeave
        {
            EmployeeId = employeeId,
            LeaveType = leaveType,
            StartDate = new DateOnly(leaveYear, 2, 8),
            EndDate = new DateOnly(leaveYear, 2, 11),
            AnnualDays = 5,
            TotalDays = 5,
            Status = LeaveStatus.Pending
        };

        _harness.Context.EmployeeLeaves.Add(leave);

        _harness.Context.SaveChanges();

        return (employeeId, leave.Id);
    }

    // Default window is deliberately anchored to the REAL UTC clock
    // (2026-01-01 .. today+30): the allocator enforces approval-instant
    // validity (ValidFrom <= today <= ValidTo) AND ValidFrom.Year == bucket
    // year, so a fixture that expects consumption must sit inside the
    // current window on whatever date the suite runs. Contract-shaped
    // windows (2027-01-01 .. 2027-06-30) are asserted by the
    // generation/expiry lifecycle tests, not here.
    private EmployeeLeaveCarryForward SeedApprovedCarryForward(
        int employeeId,
        int approvedDays,
        int consumedDays = 0,
        DateOnly? validFrom = null,
        DateOnly? validTo = null)
    {
        var row = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: validFrom ?? new DateOnly(2026, 1, 1),
            validTo: validTo ?? CarryForwardTestHarness.Today.AddDays(30),
            consumedDays: consumedDays);

        row.ApprovedDays = approvedDays;

        _harness.Context.SaveChanges();

        return row;
    }


    [Fact]
    public async Task NoCarryForward_SingleBalanceAllocation_WithNullCarryForwardId()
    {
        var (employeeId, leaveId) = SeedLeave(21, 0);

        var charges = await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2027, 5) });

        var allocation = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .Single();

        Assert.Equal(leaveId, allocation.EmployeeLeaveId);
        Assert.Equal(employeeId, allocation.EmployeeId);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocation.LeaveConsumptionSource);
        Assert.Null(allocation.CarryForwardId);
        Assert.Equal(2027, allocation.Year);
        Assert.Equal(5, allocation.Days);

        // No carry-forward => the whole bucket is charged to the balance.
        Assert.Equal(5, Assert.Single(charges).Days);
        Assert.Equal(2027, charges[0].Year);
    }

    [Fact]
    public async Task CarryForwardFirst_Q72Example_CarryForwardExhaustedBeforeBalance()
    {
        // Q7-2 binding example: entitlement 30 + carry-forward 5, leave 8
        // => 5 days from carry-forward, 3 days from the balance. The
        // bucket/fixture year is the approval-instant window's year (see
        // SeedApprovedCarryForward) — the split mechanics are year-agnostic.
        var (employeeId, leaveId) = SeedLeave(30, 0, leaveYear: 2026);

        var carryForward = SeedApprovedCarryForward(
            employeeId,
            approvedDays: 5);

        var charges = await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2026, 8) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Equal(2, allocations.Count);

        var carryRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.CarryForward);
        Assert.Equal(carryForward.Id, carryRow.CarryForwardId);
        Assert.Equal(5, carryRow.Days);

        var balanceRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.Balance);
        Assert.Null(balanceRow.CarryForwardId);
        Assert.Equal(3, balanceRow.Days);

        // Carry-forward is consumed FIRST — the balance is only debited
        // for the 3 days the carry-forward bucket could not cover.
        Assert.Equal(3, Assert.Single(charges).Days);

        // CF.ConsumedDays grows by the CF-covered days only.
        Assert.Equal(5, _harness.Reload(carryForward.Id).ConsumedDays);
    }

    [Fact]
    public async Task CarryForwardFirst_BothEntitlementsContribute_SplitRecorded()
    {
        // Current entitlement: 10 - 8 = 2 days remaining; carry-forward 2.
        var (employeeId, leaveId) = SeedLeave(10, 8, leaveYear: 2026);

        var carryForward = SeedApprovedCarryForward(
            employeeId,
            approvedDays: 2);

        var charges = await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .OrderBy(x => x.LeaveConsumptionSource)
            .ToList();

        Assert.Equal(2, allocations.Count);

        // Carry-forward first: its 2 days go before any balance day.
        var carryRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.CarryForward);
        Assert.Equal(carryForward.Id, carryRow.CarryForwardId);
        Assert.Equal(2, carryRow.Days);

        // The remaining 3 fall back to the current entitlement.
        var balanceRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.Balance);
        Assert.Null(balanceRow.CarryForwardId);
        Assert.Equal(3, balanceRow.Days);

        // Whole days only: the split sums exactly to the bucket.
        Assert.Equal(5, balanceRow.Days + carryRow.Days);

        Assert.Equal(3, Assert.Single(charges).Days);

        Assert.Equal(2, carryForward.ConsumedDays);
    }

    [Fact]
    public async Task NullCarryForwardId_IfAndOnlyIf_SourceIsBalance()
    {
        var (employeeId, leaveId) = SeedLeave(1, 0, leaveYear: 2026);

        // 5-day bucket, carry-forward covers 3 => a Balance row (2) and a
        // CarryForward row (3) must both exist for the same leave/year.
        SeedApprovedCarryForward(employeeId, approvedDays: 3);

        await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Equal(2, allocations.Count);

        foreach (var allocation in allocations)
        {
            if (allocation.LeaveConsumptionSource == LeaveConsumptionSource.Balance)
            {
                Assert.Null(allocation.CarryForwardId);
            }
            else
            {
                Assert.Equal(
                    LeaveConsumptionSource.CarryForward,
                    allocation.LeaveConsumptionSource);

                Assert.NotNull(allocation.CarryForwardId);
            }
        }
    }

    [Fact]
    public async Task SecondAllocationForSameLeaveYear_IsSkipped_OneBalanceRow_AndNoDoubleConsumption()
    {
        var (employeeId, leaveId) = SeedLeave(10, 8, leaveYear: 2026);

        var carryForward = SeedApprovedCarryForward(employeeId, 2);

        var leave = LoadLeave(leaveId);

        var firstCharges = await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2026, 5) });

        var secondCharges = await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Equal(2, allocations.Count);
        Assert.Equal(
            1,
            allocations.Count(x =>
                x.LeaveConsumptionSource == LeaveConsumptionSource.Balance));

        // Carry-forward took its 2 days first; the balance took 3.
        Assert.Equal(3, Assert.Single(firstCharges).Days);

        // Idempotent re-run reports the same recorded balance share — the
        // caller can charge UsedDays exactly once per (leave, year).
        Assert.Equal(3, Assert.Single(secondCharges).Days);

        // ConsumedDays was not double-incremented by the second call.
        Assert.Equal(
            2,
            _harness.Reload(carryForward.Id).ConsumedDays);
    }

    [Fact]
    public async Task PendingCarryForward_IsNotConsumable()
    {
        // Zero current-entitlement remaining forces the allocator to
        // consult carry-forward — which must refuse a Pending row.
        var (employeeId, leaveId) = SeedLeave(0, 0);

        _harness.Context.EmployeeLeaveCarryForwards.Add(
            new EmployeeLeaveCarryForward
            {
                EmployeeId = employeeId,
                LeaveType = LeaveType.Annual,
                SourceYear = 2026,
                EligibleDays = 5,
                Status = CarryForwardStatus.Pending,
                ValidFrom = new DateOnly(2027, 1, 1),
                ValidTo = new DateOnly(2027, 6, 30)
            });

        _harness.Context.SaveChanges();

        await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2027, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocations[0].LeaveConsumptionSource);
        Assert.Equal(5, allocations[0].Days);

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveCarryForwards.Single().ConsumedDays);
    }

    [Fact]
    public async Task CarryForwardNotYetValid_IsNotConsumable()
    {
        var (_, leaveId) = SeedLeave(0, 0, leaveYear: 2026);

        var leave = LoadLeave(leaveId);

        // Approval-instant validity: ValidFrom in the future.
        SeedApprovedCarryForward(
            leave.EmployeeId,
            approvedDays: 5,
            validFrom: CarryForwardTestHarness.Today.AddDays(1),
            validTo: CarryForwardTestHarness.Today.AddDays(180));

        await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocations[0].LeaveConsumptionSource);
        Assert.Equal(5, allocations[0].Days);
    }

    [Fact]
    public async Task CarryForwardPastValidity_IsNotConsumable()
    {
        var (_, leaveId) = SeedLeave(0, 0, leaveYear: 2025);

        var leave = LoadLeave(leaveId);

        SeedApprovedCarryForward(
            leave.EmployeeId,
            approvedDays: 5,
            validFrom: CarryForwardTestHarness.Today.AddDays(-400),
            validTo: CarryForwardTestHarness.Today.AddDays(-1));

        await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2025, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocations[0].LeaveConsumptionSource);
    }

    [Fact]
    public async Task CarryForwardCappedByRemainingDays_OverflowStaysWithBalance()
    {
        var (employeeId, leaveId) = SeedLeave(10, 10, leaveYear: 2026); // 0 remaining

        SeedApprovedCarryForward(employeeId, approvedDays: 2);

        await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Equal(2, allocations.Count);

        var balanceRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.Balance);
        var carryRow = allocations.Single(x =>
            x.LeaveConsumptionSource == LeaveConsumptionSource.CarryForward);

        // Carry-forward covers only its 2 remaining days; the other 3
        // stay with the current entitlement (existing overdraw absorbed).
        Assert.Equal(3, balanceRow.Days);
        Assert.Equal(2, carryRow.Days);
    }

    [Fact]
    public async Task ZeroDaysBucket_SkipsEntirely()
    {
        var (_, leaveId) = SeedLeave(10, 0);

        await _allocator.AllocateAnnualLeaveAsync(
            LoadLeave(leaveId),
            new[] { (2027, 0) });

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveConsumptionAllocations.Count());
    }

    [Fact]
    public async Task NegativeDays_Rejected_WithoutWritingAllocations()
    {
        var (_, leaveId) = SeedLeave(10, 0);

        var leave = LoadLeave(leaveId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _allocator.AllocateAnnualLeaveAsync(
                leave,
                new[] { (2027, -1) }));

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveConsumptionAllocations.Count());
    }

    [Fact]
    public async Task OtherYearBucket_DoesNotConsumeThatCarryForward()
    {
        var (_, leaveId) = SeedLeave(2, 1); // 2027 balance: 1 remaining

        var leave = LoadLeave(leaveId);

        // The carry-forward row belongs to the 2027 target year — a 2026
        // bucket must never consume it (year-anchored validity).
        SeedApprovedCarryForward(
            leave.EmployeeId,
            approvedDays: 5,
            validFrom: new DateOnly(2027, 1, 1),
            validTo: new DateOnly(2027, 6, 30));

        await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2026, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(2026, allocations[0].Year);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocations[0].LeaveConsumptionSource);
        Assert.Equal(5, allocations[0].Days);

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveCarryForwards.Single().ConsumedDays);
    }

    [Fact]
    public async Task NonAnnualLeave_NeverConsumesCarryForward()
    {
        // Zero remaining forces carry-forward consultation — the Annual
        // standing rule must still refuse it for a Sick leave.
        var (_, leaveId) = SeedLeave(
            0,
            0,
            leaveType: LeaveType.Sick);

        var leave = LoadLeave(leaveId);

        SeedApprovedCarryForward(leave.EmployeeId, approvedDays: 5);

        await _allocator.AllocateAnnualLeaveAsync(
            leave,
            new[] { (2027, 5) });

        var allocations = _harness.Context
            .EmployeeLeaveConsumptionAllocations
            .ToList();

        Assert.Single(allocations);
        Assert.Equal(
            LeaveConsumptionSource.Balance,
            allocations[0].LeaveConsumptionSource);

        Assert.Equal(
            0,
            _harness.Context.EmployeeLeaveCarryForwards.Single().ConsumedDays);
    }
}
