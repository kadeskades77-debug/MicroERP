using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MicroERP.CarryForwardTests;

/// <summary>
/// Q7 (Agent 2): eligibility caller (ruling 9/10), the single expiry
/// mutator (ruling 5), and the ruling-12 Status concurrency token.
/// </summary>
public sealed class CarryForwardBalanceLifecycleTests : IDisposable
{
    private readonly CarryForwardTestHarness _harness = new();

    private readonly LeaveCarryForwardMaintenanceService _maintenance;

    public CarryForwardBalanceLifecycleTests()
    {
        _maintenance = new LeaveCarryForwardMaintenanceService(
            _harness.Context,
            _harness.Generator,
            NullLogger<LeaveCarryForwardMaintenanceService>.Instance);
    }

    public void Dispose()
    {
        _harness.Dispose();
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


    // =========================
    // Generation (rulings 9/10)
    // =========================

    [Fact]
    public async Task Generate_InsideWindow_CreatesPendingRow_WithContractDates()
    {
        var employeeId = _harness.SeedEmployee("gen-ok");

        SeedBalance(employeeId, 2026, totalDays: 30, usedDays: 10);

        var processed = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 1, 15));

        Assert.Equal(1, processed);

        var row = _harness.Context.EmployeeLeaveCarryForwards.Single();

        Assert.Equal(CarryForwardStatus.Pending, row.Status);
        Assert.Equal(LeaveType.Annual, row.LeaveType);
        Assert.Equal(2026, row.SourceYear);
        Assert.Equal(20, row.EligibleDays);
        Assert.Equal(new DateOnly(2027, 1, 1), row.ValidFrom);
        Assert.Equal(new DateOnly(2027, 6, 30), row.ValidTo);
    }

    [Fact]
    public async Task Generate_RepeatedRuns_NeverDuplicateRows()
    {
        var employeeId = _harness.SeedEmployee("gen-idem");

        SeedBalance(employeeId, 2026, 30, 5);

        var first = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 1, 2));

        var second = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 1, 3));

        var third = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 2, 1));

        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal(1, third);
        Assert.Equal(1, _harness.Context.EmployeeLeaveCarryForwards.Count());
    }

    [Fact]
    public async Task Generate_OutsideTimingWindow_Skips_WithoutThrowing()
    {
        var employeeId = _harness.SeedEmployee("gen-skip");

        SeedBalance(employeeId, 2026, 30, 5);

        // After June 30 of the target year (today's real date is also
        // outside the window) and before January 1 — both must skip.
        var afterWindow = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2026, 7, 1));

        var beforeWindow = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 12, 31));

        Assert.Equal(0, afterWindow);
        Assert.Equal(0, beforeWindow);
        Assert.Equal(0, _harness.Context.EmployeeLeaveCarryForwards.Count());
    }

    [Fact]
    public async Task Generate_RequiresSourceYearRemainingDaysGreaterThanZero()
    {
        var eligible = _harness.SeedEmployee("gen-pos");
        var zero = _harness.SeedEmployee("gen-zero");
        var negative = _harness.SeedEmployee("gen-neg");
        var missing = _harness.SeedEmployee("gen-none");

        SeedBalance(eligible, 2026, 30, 10); // Remaining 20 > 0
        SeedBalance(zero, 2026, 30, 30);     // Remaining 0
        SeedBalance(negative, 2026, 10, 25); // Remaining -15

        var processed = await _maintenance.GeneratePendingCarryForwardsAsync(
            new DateOnly(2027, 1, 10));

        Assert.Equal(1, processed);

        var row = _harness.Context.EmployeeLeaveCarryForwards.Single();
        Assert.Equal(eligible, row.EmployeeId);

        // `missing` employee has no source-year balance at all.
        Assert.True(missing > 0);
    }


    // =========================
    // Expiry pass (ruling 5)
    // =========================

    [Fact]
    public async Task Expiry_PendingRowPastValidTo_LapsesToExpired_WithExpiredOnOnly()
    {
        var employeeId = _harness.SeedEmployee("exp-pend");

        var lapsed = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Pending,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(-1));

        var stillValid = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Pending,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(10));

        var touched = await _maintenance.RunExpiryPassAsync(
            CarryForwardTestHarness.Today);

        Assert.Equal(1, touched);

        var expired = _harness.Reload(lapsed.Id);
        Assert.Equal(CarryForwardStatus.Expired, expired.Status);
        Assert.NotNull(expired.ExpiredOn);
        // A pending row never granted days — ExpiredOn is its lapse
        // stamp; ExpiredDays accounts approved days only.
        Assert.Equal(0, expired.ExpiredDays);

        var untouched = _harness.Reload(stillValid.Id);
        Assert.Equal(CarryForwardStatus.Pending, untouched.Status);
        Assert.Null(untouched.ExpiredOn);
        Assert.Equal(0, untouched.ExpiredDays);
    }

    [Fact]
    public async Task Expiry_ApprovedRowPastValidTo_AccruesRemainingIntoExpiredDays()
    {
        var employeeId = _harness.SeedEmployee("exp-appr");

        var row = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(-1),
            consumedDays: 4);

        row.ApprovedDays = 10;
        _harness.Context.SaveChanges();

        var touched = await _maintenance.RunExpiryPassAsync(
            CarryForwardTestHarness.Today);

        Assert.Equal(1, touched);

        var expired = _harness.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Expired, expired.Status);
        Assert.NotNull(expired.ExpiredOn);
        // remaining = 10 - 4 - 0 = 6
        Assert.Equal(6, expired.ExpiredDays);
        Assert.Equal(0, expired.RemainingDays);
    }

    [Fact]
    public async Task Expiry_ApprovedFullyConsumed_FlipsStatus_WithZeroAccrual()
    {
        var employeeId = _harness.SeedEmployee("exp-full");

        var row = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(-3),
            consumedDays: 5);

        row.ApprovedDays = 5;
        _harness.Context.SaveChanges();

        await _maintenance.RunExpiryPassAsync(CarryForwardTestHarness.Today);

        var expired = _harness.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Expired, expired.Status);
        Assert.Equal(0, expired.ExpiredDays);
        Assert.Equal(0, expired.RemainingDays);
    }

    [Fact]
    public async Task Expiry_RejectedAndStillValidApprovedRows_Untouched()
    {
        var employeeId = _harness.SeedEmployee("exp-mix");

        var rejected = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Rejected,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(-5));

        var validApproved = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: new DateOnly(2027, 1, 1),
            validTo: new DateOnly(2027, 6, 30),
            consumedDays: 1);

        validApproved.ApprovedDays = 5;
        _harness.Context.SaveChanges();

        var touched = await _maintenance.RunExpiryPassAsync(
            CarryForwardTestHarness.Today);

        Assert.Equal(0, touched);

        Assert.Equal(
            CarryForwardStatus.Rejected,
            _harness.Reload(rejected.Id).Status);

        var stillApproved = _harness.Reload(validApproved.Id);
        Assert.Equal(CarryForwardStatus.Approved, stillApproved.Status);
        Assert.Equal(0, stillApproved.ExpiredDays);
        Assert.Null(stillApproved.ExpiredOn);
    }

    [Fact]
    public async Task Expiry_SecondRun_IsIdempotent()
    {
        var employeeId = _harness.SeedEmployee("exp-idem");

        var row = _harness.SeedRow(
            employeeId,
            status: CarryForwardStatus.Approved,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(-1),
            consumedDays: 2);

        row.ApprovedDays = 8;
        _harness.Context.SaveChanges();

        var first = await _maintenance.RunExpiryPassAsync(
            CarryForwardTestHarness.Today);

        var second = await _maintenance.RunExpiryPassAsync(
            CarryForwardTestHarness.Today);

        Assert.Equal(1, first);
        Assert.Equal(0, second);

        var expired = _harness.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Expired, expired.Status);
        Assert.Equal(6, expired.ExpiredDays);
    }

    [Fact]
    public async Task DailyMaintenance_EmptyStore_CompletesWithoutThrowing()
    {
        await _maintenance.RunDailyMaintenanceAsync();

        Assert.Equal(0, _harness.Context.EmployeeLeaveCarryForwards.Count());
    }


    // =========================
    // Ruling 12
    // =========================

    [Fact]
    public void EmployeeLeave_Status_IsConcurrencyToken()
    {
        var entity = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLeave));

        Assert.NotNull(entity);

        var property = entity!.FindProperty(
            nameof(EmployeeLeave.Status));

        Assert.NotNull(property);
        Assert.True(property!.IsConcurrencyToken);
    }
}
