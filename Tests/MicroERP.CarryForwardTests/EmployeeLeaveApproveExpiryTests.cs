using MicroERP.Application.Features.Leaves.EmployeeLeaves.Services;
using MicroERP.Application.Features.Leaves.LeaveCarryForwardLifecycle.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.CarryForwardTests;

/// <summary>
/// Expired or already-started pending leave requests cannot be approved:
/// ApproveAsync rejects a Pending request whose EndDate or StartDate is
/// strictly before today (UTC date-only, same convention as CancelAsync).
/// StartDate == today (same-day behavior) and future periods keep the
/// pre-existing approval behavior, and the non-Pending status check still
/// fires first.
/// </summary>
public sealed class EmployeeLeaveApproveExpiryTests : IDisposable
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

    private static DateOnly Today =>
        DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>
    /// Unpaid request with no day counters: the approval path skips every
    /// balance branch, so these tests isolate the status/date guards.
    /// </summary>
    private int SeedPendingLeave(
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        LeaveStatus status = LeaveStatus.Pending)
    {
        var leave = new EmployeeLeave
        {
            EmployeeId = employeeId,
            LeaveType = LeaveType.Unpaid,
            StartDate = startDate,
            EndDate = endDate,
            TotalDays = 1,
            Status = status
        };

        _harness.Context.EmployeeLeaves.Add(leave);
        _harness.Context.SaveChanges();

        return leave.Id;
    }


    [Fact]
    public async Task Approve_PendingLeave_EndDateBeforeToday_IsRejected()
    {
        var employeeId = _harness.SeedEmployee("exp-past");

        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today.AddDays(-5),
            endDate: Today.AddDays(-1));

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.False(result.Success);
        Assert.Contains("already ended", result.Message);

        // Nothing changed: still Pending, never approved.
        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Pending, stored.Status);
        Assert.Null(stored.ApprovedOn);
        Assert.Null(stored.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_PendingLeave_StartDateBeforeToday_EndDateToday_IsRejected()
    {
        var employeeId = _harness.SeedEmployee("exp-started-today");

        // Started yesterday, ends today: not "ended" yet (EndDate < today
        // is false) but the period has already started → rejected.
        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today.AddDays(-1),
            endDate: Today);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.False(result.Success);
        Assert.Contains("already started", result.Message);

        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Pending, stored.Status);
        Assert.Null(stored.ApprovedOn);
        Assert.Null(stored.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_PendingLeave_StartDateBeforeToday_EndDateFuture_IsRejected()
    {
        var employeeId = _harness.SeedEmployee("exp-started-future");

        // Started yesterday, still running for several more days:
        // EndDate < today is false, so only the started guard can fire.
        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today.AddDays(-1),
            endDate: Today.AddDays(5));

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.False(result.Success);
        Assert.Contains("already started", result.Message);

        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task Approve_PendingLeave_StartDateEqualsToday_PreservesApproval()
    {
        var employeeId = _harness.SeedEmployee("exp-sameday");

        // Single-day leave starting (and ending) today: StartDate == today
        // and EndDate == today must both pass the date guards — same-day
        // behavior is preserved.
        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today,
            endDate: Today);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.True(result.Success, result.Message);

        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Approved, stored.Status);
        Assert.NotNull(stored.ApprovedOn);
        Assert.Equal("approver-1", stored.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_PendingLeave_FutureEndDate_PreservesExistingBehavior()
    {
        var employeeId = _harness.SeedEmployee("exp-future");

        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today.AddDays(2),
            endDate: Today.AddDays(4));

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.True(result.Success, result.Message);

        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Approved, stored.Status);
        Assert.NotNull(stored.ApprovedOn);
        Assert.Equal("approver-1", stored.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_NonPendingLeave_OldEndDate_KeepsStatusGuardBehavior()
    {
        var employeeId = _harness.SeedEmployee("exp-nonpending");

        // Already approved AND long expired: the status guard must still
        // answer first — the expiry guard never replaces it.
        var leaveId = SeedPendingLeave(
            employeeId,
            startDate: Today.AddDays(-30),
            endDate: Today.AddDays(-20),
            status: LeaveStatus.Approved);

        var service = BuildService();

        var result = await service.ApproveAsync(leaveId, "approver-1");

        Assert.False(result.Success);
        Assert.Equal(
            "Only pending requests can be approved",
            result.Message);

        var stored = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == leaveId);
        Assert.Equal(LeaveStatus.Approved, stored.Status);
    }
}
