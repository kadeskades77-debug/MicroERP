using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

public sealed class EmployeeSpecialLeaveSnapshotTests : IDisposable
{
    // August 2027 layout (verified by fixture asserts below; +273-day
    // shift of the original November 2026 window — 273 = 39*7, so every
    // weekday is preserved exactly):
    // 08-02 Mon, 08-03 Tue, 08-04 Wed, 08-05 Thu, 08-06 Fri,
    // 08-07 Sat, 08-08 Sun, 08-09 Mon.
    private static readonly DateOnly AnnualStart = new(2027, 8, 2);
    private static readonly DateOnly AnnualEnd = new(2027, 8, 4);
    private static readonly DateOnly SickStart = new(2027, 8, 5);
    private static readonly DateOnly SickEnd = new(2027, 8, 8);
    private static readonly DateOnly SpecialStart = new(2027, 8, 3);
    private static readonly DateOnly SpecialEnd = new(2027, 8, 9);
    private static readonly int Year = 2027;

    private readonly SpecialLeaveTestHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private void AssertFixtureWeekdays()
    {
        Assert.Equal(DayOfWeek.Monday, AnnualStart.DayOfWeek);
        Assert.Equal(DayOfWeek.Wednesday, AnnualEnd.DayOfWeek);
        Assert.Equal(DayOfWeek.Thursday, SickStart.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, SickEnd.DayOfWeek);
        Assert.Equal(DayOfWeek.Friday, new DateOnly(2027, 8, 6).DayOfWeek);
        Assert.Equal(DayOfWeek.Tuesday, SpecialStart.DayOfWeek);
        Assert.Equal(DayOfWeek.Monday, SpecialEnd.DayOfWeek);
    }

    /// <summary>
    /// Seeds the Window-3 worked example: 3 Annual days (08-02..08-04) and
    /// 3 Sick days (08-05..08-08, Friday 08-06 excluded from the Sick
    /// counter), with a 5-day overlap against a 7-day Bereavement special
    /// leave (08-03..08-09): 2 overlapping Annual days + 3 overlapping
    /// Sick days = 5 overlapping days.
    /// </summary>
    private (int EmployeeId, int AnnualLeaveId, int SickLeaveId)
        SeedWorkedExample()
    {
        AssertFixtureWeekdays();

        var employeeId = _harness.SeedEmployee();

        _harness.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 3);
        _harness.SeedBalance(employeeId, LeaveType.Sick, Year, usedDays: 3);

        var annualLeave = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            AnnualStart,
            AnnualEnd,
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var sickLeave = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Sick,
            SickStart,
            SickEnd,
            annualDays: 0,
            sickDays: 3,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        return (employeeId, annualLeave.Id, sickLeave.Id);
    }

    [Fact]
    public async Task Create_WritesOperationSnapshot_WithOriginalPerTypeOverlapDistribution()
    {
        var (employeeId, annualLeaveId, sickLeaveId) =
            SeedWorkedExample();

        var result = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var specialLeaveId = result.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(specialLeaveId);

        Assert.NotNull(snapshot);
        Assert.Equal(employeeId, snapshot!.EmployeeId);

        // D1 (Window 4): both seeded regular leaves are future-dated and
        // not started, so the apply cancels them and records per-operation
        // provenance — supersedes the pre-D1 "producer not wired" empty
        // set. Overlap and balance-impact distribution below unchanged.
        Assert.Equal(2, snapshot.Cancellations.Count);
        Assert.Equal(
            new[] { annualLeaveId, sickLeaveId }.OrderBy(x => x),
            snapshot.Cancellations
                .Select(x => x.EmployeeLeaveId)
                .OrderBy(x => x));
        Assert.All(
            snapshot.Cancellations,
            x => Assert.Equal(LeaveStatus.Approved, x.PriorStatus));

        // Original overlapping days preserved per leave and consuming type.
        Assert.Equal(2, snapshot.Overlaps.Count);
        var annualOverlap = snapshot.Overlaps.Single(
            x => x.EmployeeLeaveId == annualLeaveId);
        Assert.Equal(LeaveType.Annual, annualOverlap.LeaveType);
        Assert.Equal(2, annualOverlap.Days);

        var sickOverlap = snapshot.Overlaps.Single(
            x => x.EmployeeLeaveId == sickLeaveId);
        Assert.Equal(LeaveType.Sick, sickOverlap.LeaveType);
        Assert.Equal(3, sickOverlap.Days);

        // Balance impact distribution by leave type at apply time.
        Assert.Equal(2, snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Annual).RestoredDays);
        Assert.Equal(3, snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Sick).RestoredDays);

        // Balances actually restored for the original types only (Q14).
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Sick, Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_RestoresExactOriginalTypesAndAmounts_WorkedExample()
    {
        var (employeeId, _, _) = SeedWorkedExample();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(specialLeaveId);
        Assert.NotNull(snapshot);
        Assert.Equal(2, snapshot!.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Annual).RestoredDays);
        Assert.Equal(3, snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Sick).RestoredDays);

        var cancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Re-deduction equals the recorded restore exactly (Q4) and lands on
        // the original per-type distribution (Q14): back to 3 Annual + 3 Sick.
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Sick, Year).UsedDays);

        var specialLeave = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == specialLeaveId);
        Assert.Equal(SpecialLeaveStatus.Cancelled, specialLeave.Status);
    }

    [Fact]
    public async Task Cancel_ReadsOnlySnapshot_NoRecomputeWhenCurrentStateChanged()
    {
        var (employeeId, annualLeaveId, sickLeaveId) =
            SeedWorkedExample();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
            SpecialStart));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        // Apply restored 2 Annual (3 -> 1) and 3 Sick (3 -> 0).
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Sick, Year).UsedDays);

        // Diverge the current state after apply: balances and the regular
        // leave records themselves no longer reflect the original overlap.
        var annualBalance = _harness.GetBalance(
            employeeId, LeaveType.Annual, Year);
        annualBalance.UsedDays = 10;

        var annualLeave = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == annualLeaveId);
        annualLeave.AnnualDays = 99;
        annualLeave.TotalDays = 99;

        var sickLeave = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == sickLeaveId);
        sickLeave.SickDays = 0;

        _harness.Context.SaveChanges();

        var cancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Snapshot replay only: 10 + recorded 2 and 0 + recorded 3.
        // A recompute from the mutated state would have produced 10 + 99
        // (Annual) and 0 (Sick) instead.
        Assert.Equal(12, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Sick, Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_ReDeductsExactlyTheRecordedRestore_WhenRestoreWasClamped()
    {
        var employeeId = _harness.SeedEmployee();

        // Only 1 Annual day was actually available to restore although the
        // overlap attributed 2; nothing at all on Sick.
        _harness.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 1);
        _harness.SeedBalance(employeeId, LeaveType.Sick, Year, usedDays: 0);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            AnnualStart,
            AnnualEnd,
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Sick,
            SickStart,
            SickEnd,
            annualDays: 0,
            sickDays: 3,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(specialLeaveId);
        Assert.NotNull(snapshot);

        // Overlap provenance keeps the full original attribution (Q1) ...
        Assert.Equal(2, snapshot!.Overlaps.Single(
            x => x.LeaveType == LeaveType.Annual).Days);
        Assert.Equal(3, snapshot.Overlaps.Single(
            x => x.LeaveType == LeaveType.Sick).Days);

        // ... while the replay payload records only what was really restored
        // (Q4): 1 Annual actually restored, 0 Sick -> no Sick impact row.
        var annualImpact = snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Annual);
        Assert.Equal(1, annualImpact.RestoredDays);
        Assert.DoesNotContain(
            snapshot.BalanceImpacts,
            x => x.LeaveType == LeaveType.Sick);

        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);

        var cancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Exact re-deduction: +1 (not +2), and nothing on Sick.
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Sick, Year).UsedDays);
    }

    [Fact]
    public async Task Cancel_ReactivatesOnlyRegularLeavesCancelledByThatOperation_PriorStatusPreserved()
    {
        var employeeId = _harness.SeedEmployee();

        var createA = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(createA.Success, createA.Message);
        var specialAId = createA.Data!.Id;

        var createB = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                new DateOnly(2027, 9, 4)));

        Assert.True(createB.Success, createB.Message);
        var specialBId = createB.Data!.Id;

        var cancelledByOperationA = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            new DateOnly(2027, 8, 31),
            new DateOnly(2027, 9, 2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var cancelledByEmployee = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            new DateOnly(2027, 9, 14),
            new DateOnly(2027, 9, 16),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var cancelledWhilePending = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Sick,
            new DateOnly(2027, 9, 19),
            new DateOnly(2027, 9, 21),
            annualDays: 0,
            sickDays: 3,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        // Operation A cancels two regular leaves and records provenance
        // (the producer side is the lifecycle owner; the mechanism is ours).
        cancelledWhilePending.Status = LeaveStatus.Pending;
        _harness.Context.SaveChanges();

        cancelledByOperationA.Status = LeaveStatus.Cancelled;
        cancelledWhilePending.Status = LeaveStatus.Cancelled;
        _harness.Context.SaveChanges();

        await _harness.SnapshotStore.RecordCancellationEffectAsync(
            specialAId,
            new SpecialLeaveCancellationEffectDto
            {
                EmployeeLeaveId = cancelledByOperationA.Id,
                PriorStatus = LeaveStatus.Approved,
                CancelledOn = DateTime.UtcNow
            });

        await _harness.SnapshotStore.RecordCancellationEffectAsync(
            specialAId,
            new SpecialLeaveCancellationEffectDto
            {
                EmployeeLeaveId = cancelledWhilePending.Id,
                PriorStatus = LeaveStatus.Pending,
                CancelledOn = DateTime.UtcNow
            });

        _harness.Context.SaveChanges();

        // Unrelated cancellation: no provenance row anywhere.
        cancelledByEmployee.Status = LeaveStatus.Cancelled;
        _harness.Context.SaveChanges();

        // Cancelling operation B must not touch cancellations of A (Q2).
        var cancelB = await _harness.Service.CancelAsync(
            specialBId,
            "hr-user");

        Assert.True(cancelB.Success, cancelB.Message);
        Assert.Equal(LeaveStatus.Cancelled, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledByOperationA.Id).Status);
        Assert.Equal(LeaveStatus.Cancelled, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledByEmployee.Id).Status);
        Assert.Equal(LeaveStatus.Cancelled, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledWhilePending.Id).Status);

        // Cancelling operation A reactivates exactly its own cancellations,
        // restoring each recorded prior status, and nothing else (Q2).
        var cancelA = await _harness.Service.CancelAsync(
            specialAId,
            "hr-user");

        Assert.True(cancelA.Success, cancelA.Message);
        Assert.Equal(LeaveStatus.Approved, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledByOperationA.Id).Status);
        Assert.Equal(LeaveStatus.Pending, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledWhilePending.Id).Status);
        Assert.Equal(LeaveStatus.Cancelled, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == cancelledByEmployee.Id).Status);
    }

    [Fact]
    public async Task Cancel_WithoutSnapshot_FallsBackToLegacyWholeLeaveReapply()
    {
        var employeeId = _harness.SeedEmployee();

        _harness.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 0);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            AnnualStart,
            AnnualEnd,
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var legacySpecial = _harness.SeedLegacySpecialLeave(
            employeeId,
            SpecialStart,
            SpecialEnd,
            totalDays: 7);

        var snapshot = await _harness.SnapshotStore.GetAsync(
            legacySpecial.Id);

        Assert.Null(snapshot);

        var cancel = await _harness.Service.CancelAsync(
            legacySpecial.Id,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Historical behavior preserved for pre-migration rows: whole-leave
        // re-apply (+ TotalDays for an Annual leave) because no provenance
        // exists to replay.
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
        Assert.Equal(SpecialLeaveStatus.Cancelled,
            _harness.Context.EmployeeSpecialLeaves
                .Single(x => x.Id == legacySpecial.Id).Status);
    }

    [Fact]
    public async Task Create_WithoutOverlap_RecordsEmptySnapshot_AndCancelChangesNothing()
    {
        var employeeId = _harness.SeedEmployee();

        _harness.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 5);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(specialLeaveId);

        Assert.NotNull(snapshot);
        Assert.Empty(snapshot!.Overlaps);
        Assert.Empty(snapshot.BalanceImpacts);
        Assert.Empty(snapshot.Cancellations);

        var cancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Snapshot exists -> no legacy recompute; balances untouched.
        Assert.Equal(5, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);
    }

    [Fact]
    public async Task CreateAndCancel_StillWork_EndToEnd()
    {
        var employeeId = _harness.SeedEmployee();

        _harness.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 3);

        _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            AnnualStart,
            AnnualEnd,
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
                SpecialStart));

        Assert.True(create.Success, create.Message);

        var specialLeave = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == create.Data!.Id);

        Assert.Equal(SpecialLeaveStatus.Approved, specialLeave.Status);
        Assert.Equal(SpecialStart, specialLeave.StartDate);
        Assert.Equal(SpecialEnd, specialLeave.EndDate);
        Assert.Equal(7, specialLeave.TotalDays);
        Assert.Equal("hr-user", specialLeave.ApprovedByUserId);
        Assert.NotNull(specialLeave.ApprovedOn);

        Assert.NotNull(await _harness.SnapshotStore.GetAsync(
            specialLeave.Id));

        // Apply restored only the 2 overlapping Annual days (08-03, 08-04);
        // the non-overlapping 08-02 stays deducted.
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);

        var cancel = await _harness.Service.CancelAsync(
            specialLeave.Id,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        specialLeave = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == create.Data!.Id);

        Assert.Equal(SpecialLeaveStatus.Cancelled, specialLeave.Status);

        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, Year).UsedDays);

        var secondCancel = await _harness.Service.CancelAsync(
            specialLeave.Id,
            "hr-user");

        Assert.False(secondCancel.Success);
        Assert.Contains("Only approved requests", secondCancel.Message);
    }

    [Fact]
    public async Task RecordCancellationEffect_WithoutSnapshot_Throws()
    {
        var effect = new SpecialLeaveCancellationEffectDto
        {
            EmployeeLeaveId = 1,
            PriorStatus = LeaveStatus.Approved,
            CancelledOn = DateTime.UtcNow
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _harness.SnapshotStore.RecordCancellationEffectAsync(
                999999,
                effect));
    }

    [Fact]
    public async Task RecordApply_ThrowsWhenSnapshotAlreadyExists()
    {
        var employeeId = _harness.SeedEmployee();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                SpecialStart));

        Assert.True(create.Success, create.Message);

        var duplicate = new SpecialLeaveOperationSnapshotDto
        {
            SpecialLeaveId = create.Data!.Id,
            EmployeeId = employeeId,
            AppliedOn = DateTime.UtcNow
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _harness.SnapshotStore.RecordApplyAsync(duplicate));
    }
}
