using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Agent 3 — Q9 (UTC clock), Q10 (day units), Q11 (edit window), Q12
/// (cancel timing). All dates are RELATIVE to
/// <c>DateOnly.FromDateTime(DateTime.UtcNow)</c> so the suite stays valid
/// on any run date.
/// </summary>
public sealed class EmployeeSpecialLeaveLifecycleTests : IDisposable
{
    private readonly SpecialLeaveTestHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private EmployeeSpecialLeave ReloadLeave(int id) =>
        _harness.Context.EmployeeSpecialLeaves
            .AsNoTracking()
            .Single(x => x.Id == id);

    // D4 (Window 4): past-StartDate special leaves can no longer be
    // created through the service, so lifecycle tests create a valid
    // future leave (recording real snapshot effects) and then simulate
    // time passing by moving the row directly in the store — the
    // legacy-row shape production still holds. The operation snapshot
    // keeps its recorded apply-time values, which is exactly what
    // Q3/Q4 reversal must consume.
    private void MoveLeaveInTime(
        int id,
        DateOnly startDate,
        DateOnly endDate)
    {
        var row = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == id);
        row.StartDate = startDate;
        row.EndDate = endDate;
        _harness.Context.SaveChanges();
    }

    // =====================================================================
    // Q11 — UpdateAsync (Q11 edit window; D3 reverse-and-reapply superseded
    // the Window 2 C-2 "reject balance-affecting edits" ruling)
    // =====================================================================

    [Fact]
    public async Task Update_BeforeStart_Succeeds_RecalculatesEndDate_FromFixedDuration()
    {
        // A stub current user makes the repository audit rule
        // (ApplicationDbContext.ApplyAuditRules) stamp ModifiedBy with the
        // acting user, so "ModifiedBy set" is durably assertable.
        var actingUserId = "editor-user";

        await using var auditContext = new ApplicationDbContext(
            _harness.Options,
            new StubCurrentUser { UserId = actingUserId });

        // Integration compile fix (coordinator-authorized, Phase 3c): the
        // ctor gained ILogger + IAuditService (Agent 4 R-4); recording
        // doubles keep this test's behavior identical.
        var service = new EmployeeSpecialLeaveService(
            auditContext,
            new StubSpecialLeaveQueries(),
            new StubFileStorageService(),
            new StubNotificationService(),
            new EmployeeSpecialLeaveOperationSnapshotStore(auditContext),
            _harness.Gate,
            new RecordingLogger<EmployeeSpecialLeaveService>(),
            new RecordingAuditService());

        var employeeId = _harness.SeedEmployee();

        var originalStart = Today.AddDays(10);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                originalStart));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        var created = ReloadLeave(leaveId);
        Assert.Equal(7, created.TotalDays);
        Assert.Equal(originalStart.AddDays(6), created.EndDate);

        var newStart = Today.AddDays(20);

        var update = await service.UpdateAsync(
            leaveId,
            actingUserId,
            new UpdateSpecialLeaveDto { StartDate = newStart });

        Assert.True(update.Success, update.Message);

        var updated = ReloadLeave(leaveId);
        Assert.Equal(newStart, updated.StartDate);
        // EndDate recalculated from the ORIGINAL duration (inclusive math).
        Assert.Equal(newStart.AddDays(6), updated.EndDate);
        // Duration fixed — TotalDays untouched by the edit (Q11).
        Assert.Equal(7, updated.TotalDays);
        Assert.Equal(SpecialLeaveStatus.Approved, updated.Status);
        Assert.Equal(actingUserId, updated.ModifiedBy);
        Assert.NotNull(updated.ModifiedOn);
    }

    [Fact]
    public async Task Update_OnOrAfterStart_IsRejected_WithNoDateMutation()
    {
        var employeeIdStartingToday = _harness.SeedEmployee();
        var employeeIdStartedYesterday = _harness.SeedEmployee();

        var startToday = await _harness.Service.CreateAsync(
            employeeIdStartingToday,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today));

        Assert.True(startToday.Success, startToday.Message);

        // D4 (Window 4) rejects creating a past StartDate, so the
        // "started yesterday" leave is seeded directly — the legacy-row
        // shape that still exists in production. Behavior under test
        // (Q11 on/after-start rejection) is unchanged.
        var startYesterday = _harness.SeedLegacySpecialLeave(
            employeeIdStartedYesterday,
            Today.AddDays(-1),
            Today.AddDays(5),
            7);

        const string expected =
            "Special leave cannot be edited on or after its start date.";

        var editToday = await _harness.Service.UpdateAsync(
            startToday.Data!.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(20) });

        Assert.False(editToday.Success);
        Assert.Equal(expected, editToday.Message);

        var editYesterday = await _harness.Service.UpdateAsync(
            startYesterday.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(20) });

        Assert.False(editYesterday.Success);
        Assert.Equal(expected, editYesterday.Message);

        // Zero date mutation on both rejected edits.
        var untouchedToday = ReloadLeave(startToday.Data.Id);
        Assert.Equal(Today, untouchedToday.StartDate);
        Assert.Equal(Today.AddDays(6), untouchedToday.EndDate);
        Assert.Equal(7, untouchedToday.TotalDays);

        var untouchedYesterday = ReloadLeave(startYesterday.Id);
        Assert.Equal(Today.AddDays(-1), untouchedYesterday.StartDate);
        Assert.Equal(Today.AddDays(5), untouchedYesterday.EndDate);
        Assert.Equal(7, untouchedYesterday.TotalDays);
    }

    [Fact]
    public async Task Update_NewStartDateNotInTheFuture_IsRejected()
    {
        var employeeId = _harness.SeedEmployee();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        const string expected =
            "The new start date must be in the future.";

        var editToToday = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today });

        Assert.False(editToToday.Success);
        Assert.Equal(expected, editToToday.Message);

        var editToPast = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(-3) });

        Assert.False(editToPast.Success);
        Assert.Equal(expected, editToPast.Message);

        var untouched = ReloadLeave(leaveId);
        Assert.Equal(Today.AddDays(10), untouched.StartDate);
        Assert.Equal(Today.AddDays(16), untouched.EndDate);
        Assert.Equal(7, untouched.TotalDays);
    }

    [Fact]
    public async Task Update_NewWindowOverlappingAnotherApprovedSpecialLeave_IsRejected()
    {
        var employeeId = _harness.SeedEmployee();

        var createA = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(createA.Success, createA.Message);

        var createB = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(30)));

        Assert.True(createB.Success, createB.Message);
        var leaveBId = createB.Data!.Id;

        var edit = await _harness.Service.UpdateAsync(
            leaveBId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(12) });

        Assert.False(edit.Success);
        Assert.Equal(
            "Employee already has another special leave during this period.",
            edit.Message);

        var untouched = ReloadLeave(leaveBId);
        Assert.Equal(Today.AddDays(30), untouched.StartDate);
        Assert.Equal(Today.AddDays(36), untouched.EndDate);
    }

    [Fact]
    public async Task Update_WithBalanceImpacts_ReversesOldWindow_AndAppliesNewWindow()
    {
        var employeeId = _harness.SeedEmployee();

        // Worked-example shape (Agent 1 fixture, relative dates): an
        // approved regular Annual leave overlapping the special window with
        // a seeded balance, so apply records overlaps + balance impacts.
        // Window 2 rejected this edit under the C-2 guard; D3 supersedes it
        // with reverse-and-reapply (Window 4 product decisions) — this test
        // was reworked by the coordinator during Window 4 recovery.
        var regularStart = Today.AddDays(10);

        _harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            regularStart.Year,
            usedDays: 3);

        var regular = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            regularStart,
            regularStart.AddDays(2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                regularStart));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(leaveId);
        Assert.NotNull(snapshot);
        Assert.True(snapshot!.Overlaps.Count > 0);
        Assert.True(snapshot.BalanceImpacts.Count > 0);

        // Apply restored overlap days from the seeded balance, and D1
        // cancelled the not-yet-started regular leave.
        Assert.True(
            _harness.GetBalance(
                employeeId, LeaveType.Annual, regularStart.Year).UsedDays < 3);
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves.AsNoTracking()
                .Single(x => x.Id == regular.Id).Status);

        // D3: the edit succeeds — the old window's balance effect and
        // cancellation are reversed from the snapshot, then the (empty)
        // new window's effect is applied fresh.
        var newStart = Today.AddDays(30);
        var edit = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = newStart });

        Assert.True(edit.Success, edit.Message);

        var edited = ReloadLeave(leaveId);
        Assert.Equal(newStart, edited.StartDate);
        Assert.Equal(newStart.AddDays(6), edited.EndDate);
        Assert.Equal(7, edited.TotalDays);

        // Reverse: exactly the recorded RestoredDays re-deducted — balance
        // back to its pre-apply seeded value; the new window has no
        // overlap, so nothing new is restored (no cumulative effect).
        Assert.Equal(
            3,
            _harness.GetBalance(
                employeeId, LeaveType.Annual, regularStart.Year).UsedDays);

        // The regular leave THIS operation cancelled is reactivated by the
        // provenance-scoped reverse (D1.4).
        Assert.Equal(
            LeaveStatus.Approved,
            _harness.Context.EmployeeLeaves.AsNoTracking()
                .Single(x => x.Id == regular.Id).Status);

        // Snapshot replaced for the empty new window — no stale effects
        // from the old window survive the edit (D3.5).
        var newSnapshot = await _harness.SnapshotStore.GetAsync(leaveId);
        Assert.NotNull(newSnapshot);
        Assert.Empty(newSnapshot!.Overlaps);
        Assert.Empty(newSnapshot.BalanceImpacts);
        Assert.Empty(newSnapshot.Cancellations);
    }

    [Fact]
    public async Task Update_NewWindowOverlappingApprovedRegularLeave_CancelsIt_AndRecordsNewProvenance()
    {
        var employeeId = _harness.SeedEmployee();

        // Create with NO regular leave overlap first (empty snapshot).
        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(leaveId);
        Assert.NotNull(snapshot);
        Assert.Empty(snapshot!.Overlaps);
        Assert.Empty(snapshot.BalanceImpacts);

        // Seed an approved regular leave inside the NEW window only.
        var newStart = Today.AddDays(20);

        var regular = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            newStart.AddDays(1),
            newStart.AddDays(3),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        // D3 supersedes the Window 2 C-2 rejection: the edit succeeds and
        // the new window's eligible regular leave goes through the normal
        // apply rules (D1 cancels it with provenance). Reworked by the
        // coordinator during Window 4 recovery.
        var edit = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = newStart });

        Assert.True(edit.Success, edit.Message);

        var edited = ReloadLeave(leaveId);
        Assert.Equal(newStart, edited.StartDate);
        Assert.Equal(newStart.AddDays(6), edited.EndDate);

        // D1: the new window's not-yet-started regular leave is cancelled.
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves.AsNoTracking()
                .Single(x => x.Id == regular.Id).Status);

        // ...and the replaced snapshot records the new window's overlap +
        // cancellation provenance (D3.5 / D1.3).
        var newSnapshot = await _harness.SnapshotStore.GetAsync(leaveId);
        Assert.NotNull(newSnapshot);
        Assert.NotEmpty(newSnapshot!.Overlaps);
        Assert.Single(newSnapshot.Cancellations);
        Assert.Equal(
            regular.Id, newSnapshot.Cancellations[0].EmployeeLeaveId);
        Assert.Equal(
            LeaveStatus.Approved, newSnapshot.Cancellations[0].PriorStatus);
    }

    [Fact]
    public async Task Update_CancelledLeave_IsRejected()
    {
        var employeeId = _harness.SeedEmployee();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        var cancel = await _harness.Service.CancelAsync(leaveId, "hr-user");
        Assert.True(cancel.Success, cancel.Message);

        var edit = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(30) });

        Assert.False(edit.Success);
        Assert.Equal("Only approved requests can be edited", edit.Message);

        // Cancelled leave untouched by the rejected edit.
        var untouched = ReloadLeave(leaveId);
        Assert.Equal(SpecialLeaveStatus.Cancelled, untouched.Status);
        Assert.Equal(Today.AddDays(10), untouched.StartDate);
        Assert.Equal(Today.AddDays(16), untouched.EndDate);
        Assert.Equal(7, untouched.TotalDays);
    }

    [Fact]
    public async Task Update_NonexistentId_ReturnsNotFound()
    {
        var update = await _harness.Service.UpdateAsync(
            999999,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(5) });

        Assert.False(update.Success);
        Assert.Equal("Special leave not found", update.Message);
    }

    // =====================================================================
    // Q12 — CancelAsync timing (coordinator ruling C-1)
    // =====================================================================

    [Fact]
    public async Task Cancel_BeforeStart_Succeeds_WithFullExactSnapshotReversal()
    {
        var employeeId = _harness.SeedEmployee();

        // Pick a start whose 3-day regular-leave span contains no Friday,
        // so the restored amount is deterministic (Q10 pool = 3 days).
        var start = Today.AddDays(10);
        while (start.DayOfWeek is DayOfWeek.Wednesday
            or DayOfWeek.Thursday
            or DayOfWeek.Friday)
        {
            start = start.AddDays(1);
        }

        _harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            start.Year,
            usedDays: 3);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            start,
            start.AddDays(2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                start));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        // Apply restored exactly the 3 overlapping Annual days (Q14/Q4).
        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Annual, start.Year).UsedDays);

        var cancel = await _harness.Service.CancelAsync(leaveId, "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        var cancelled = ReloadLeave(leaveId);
        Assert.Equal(SpecialLeaveStatus.Cancelled, cancelled.Status);
        // Before-start cancel: no date mutation at all (Q12).
        Assert.Equal(start, cancelled.StartDate);
        Assert.Equal(start.AddDays(6), cancelled.EndDate);
        Assert.Equal(7, cancelled.TotalDays);

        // Q4 regression: full snapshot reversal, exactly the recorded
        // restore (no proration by the cancellation date).
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, start.Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_MidLeave_TruncatesToCancellationDate_PreservesStartDate()
    {
        var employeeId = _harness.SeedEmployee();

        var start = Today.AddDays(-3); // EndDate = Today + 3 → in progress
        // The regular leave must overlap the CREATE window for the apply to
        // record balance effects; the special row is moved back in time
        // afterwards (see MoveLeaveInTime).
        var regularStart = Today.AddDays(10);

        _harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            regularStart.Year,
            usedDays: 3);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            regularStart,
            regularStart.AddDays(2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        // D4 (Window 4) rejects past StartDate creates: the leave is
        // created with a valid future date (recording snapshot effects
        // exactly as production would), then moved back in time directly
        // in the store to simulate a legacy mid-flight row.
        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        MoveLeaveInTime(leaveId, start, start.AddDays(6));

        var created = ReloadLeave(leaveId);
        Assert.Equal(start, created.StartDate);
        Assert.Equal(start.AddDays(6), created.EndDate);
        Assert.Equal(7, created.TotalDays);

        // Overlap restored at least 2 of the 3 seeded Annual days.
        var usedAfterCreate = _harness.GetBalance(
            employeeId, LeaveType.Annual, regularStart.Year).UsedDays;
        Assert.True(usedAfterCreate < 3);

        var cancel = await _harness.Service.CancelAsync(leaveId, "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        var cancelled = ReloadLeave(leaveId);
        Assert.Equal(SpecialLeaveStatus.Cancelled, cancelled.Status);
        // Q12: EndDate = cancellation date (today, UTC date-only).
        Assert.Equal(Today, cancelled.EndDate);
        // Inclusive calendar-day span of the ACTUAL leave period (Q10 unit).
        Assert.Equal(
            Today.DayNumber - start.DayNumber + 1,
            cancelled.TotalDays);
        Assert.Equal(4, cancelled.TotalDays);
        // Original StartDate preserved.
        Assert.Equal(start, cancelled.StartDate);

        // Q4: full snapshot reversal regardless of the truncation date.
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, regularStart.Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_AfterEnd_IsRejected_AndLeaveUntouched()
    {
        var employeeId = _harness.SeedEmployee();

        var start = Today.AddDays(-10); // EndDate = Today - 4 → ended
        // Regular leave overlaps the CREATE window (D4: past creates are
        // rejected; the special row is moved back in time afterwards).
        var regularStart = Today.AddDays(10);

        _harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            regularStart.Year,
            usedDays: 3);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            regularStart,
            regularStart.AddDays(2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        MoveLeaveInTime(leaveId, start, start.AddDays(6));

        var usedAfterCreate = _harness.GetBalance(
            employeeId, LeaveType.Annual, regularStart.Year).UsedDays;
        Assert.True(usedAfterCreate < 3);

        var cancel = await _harness.Service.CancelAsync(leaveId, "hr-user");

        Assert.False(cancel.Success);
        Assert.Equal(
            "Special leave cannot be cancelled after it has ended.",
            cancel.Message);

        // Leave fully untouched: status, dates and balances.
        var untouched = ReloadLeave(leaveId);
        Assert.Equal(SpecialLeaveStatus.Approved, untouched.Status);
        Assert.Equal(start, untouched.StartDate);
        Assert.Equal(start.AddDays(6), untouched.EndDate);
        Assert.Equal(7, untouched.TotalDays);
        Assert.Equal(usedAfterCreate, _harness.GetBalance(
            employeeId, LeaveType.Annual, regularStart.Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_OnEndDateDay_IsAllowed_AndTruncationIsNoOp()
    {
        var employeeId = _harness.SeedEmployee();

        var start = Today.AddDays(-6); // EndDate = Today exactly

        // D4: created with a valid future date, then moved back in time so
        // EndDate lands exactly on today (legacy row simulation).
        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        MoveLeaveInTime(leaveId, start, Today);

        Assert.Equal(Today, ReloadLeave(leaveId).EndDate);

        var cancel = await _harness.Service.CancelAsync(leaveId, "hr-user");

        // "While in progress" includes the EndDate day (inclusive).
        Assert.True(cancel.Success, cancel.Message);

        var cancelled = ReloadLeave(leaveId);
        Assert.Equal(SpecialLeaveStatus.Cancelled, cancelled.Status);
        Assert.Equal(start, cancelled.StartDate);
        // Truncation is a no-op: EndDate already == today.
        Assert.Equal(Today, cancelled.EndDate);
        Assert.Equal(7, cancelled.TotalDays);
    }

    // =====================================================================
    // Q10 — day units
    // =====================================================================

    [Fact]
    public async Task Create_SpecialLeaveStartingOnFriday_CountsCalendarDaysIncludingFridays()
    {
        var employeeId = _harness.SeedEmployee();

        var friday = Today;
        while (friday.DayOfWeek != DayOfWeek.Friday)
        {
            friday = friday.AddDays(1);
        }

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                friday));

        Assert.True(create.Success, create.Message);

        var leave = ReloadLeave(create.Data!.Id);

        Assert.Equal(DayOfWeek.Friday, leave.StartDate.DayOfWeek);
        // Special Leave = calendar days INCLUDING Fridays (Q10): the policy
        // span is counted in full even though it starts on a Friday.
        Assert.Equal(7, leave.TotalDays);
        Assert.Equal(friday.AddDays(6), leave.EndDate);
        Assert.Equal(DayOfWeek.Thursday, leave.EndDate.DayOfWeek);
        // Inclusive arithmetic: EndDate - StartDate + 1 == TotalDays.
        Assert.Equal(
            leave.TotalDays,
            leave.EndDate.DayNumber - leave.StartDate.DayNumber + 1);
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string? UserId { get; set; }
        public string? UserName { get; set; }
        public bool IsAuthenticated { get; set; } = true;
    }
}
