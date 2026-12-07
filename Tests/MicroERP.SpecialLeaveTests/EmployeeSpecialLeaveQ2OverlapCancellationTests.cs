using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Window 4 / D1 (Q2): automatic cancellation of eligible overlapping
/// regular leaves when a Special Leave is applied, provenance recorded in
/// the operation snapshot, and selective restoration on Special Leave
/// cancel. Eligibility = not started (StartDate &gt; today, UTC date-only,
/// the repo's own inclusive started-guard convention from
/// EmployeeLeaveService). Balance arithmetic (Q1/Q4/Q14) and attendance
/// records must be untouched by the cancellation wiring.
/// </summary>
public sealed class EmployeeSpecialLeaveQ2OverlapCancellationTests : IDisposable
{
    private static readonly DateOnly Today =
        DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly SpecialLeaveTestHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    // ------------------------------------------------------------------
    // 1. Future-dated approved regular leave -> Cancelled + provenance row
    // ------------------------------------------------------------------

    [Fact]
    public async Task Create_OverFutureApprovedRegularLeave_CancelsIt_AndRecordsProvenance()
    {
        var employeeId = _harness.SeedEmployee();

        var regularStart = Today.AddDays(10);
        _harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            regularStart.Year,
            usedDays: 5);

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

        // Durable ModifiedBy comes from ApplicationDbContext.ApplyAuditRules
        // via the ambient ICurrentUserService (null in the default harness
        // context — Agent 3 §11.2). Production passes User.GetUserId() as
        // both the service userId and the ambient user, so this test runs
        // the apply through a context that carries the acting user; the
        // durable "hr-user" stamp is the production contract.
        await using var actorContext = new ApplicationDbContext(
            _harness.Options,
            new StubCurrentUser { UserId = "hr-user" });

        var actorService = new EmployeeSpecialLeaveService(
            actorContext,
            new StubSpecialLeaveQueries(),
            new StubFileStorageService(),
            new StubNotificationService(),
            new EmployeeSpecialLeaveOperationSnapshotStore(actorContext),
            _harness.Gate,
            new RecordingLogger<EmployeeSpecialLeaveService>(),
            new RecordingAuditService());

        var create = await actorService.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                regularStart.AddDays(1)));

        Assert.True(create.Success, create.Message);
        Assert.NotNull(create.Data);

        // AsNoTracking: the harness context still tracks the pre-create
        // seed instance, so the durable store values must be read fresh.
        var reloaded = _harness.Context.EmployeeLeaves
            .AsNoTracking()
            .Single(x => x.Id == regular.Id);
        Assert.Equal(LeaveStatus.Cancelled, reloaded.Status);
        Assert.Equal("hr-user", reloaded.ModifiedBy);
        Assert.NotNull(reloaded.ModifiedOn);

        var snapshot = await _harness.SnapshotStore.GetAsync(
            create.Data!.Id);

        Assert.NotNull(snapshot);
        Assert.Single(snapshot!.Cancellations);

        var effect = snapshot.Cancellations.Single();
        Assert.Equal(regular.Id, effect.EmployeeLeaveId);
        Assert.Equal(LeaveStatus.Approved, effect.PriorStatus);
        Assert.True(
            effect.CancelledOn <= DateTime.UtcNow.AddMinutes(1),
            "CancelledOn must be stamped at apply time.");
    }

    // ------------------------------------------------------------------
    // 2. Already-started regular leave stays Approved (matrix B4)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Create_OverAlreadyStartedRegularLeave_LeavesItApproved_NoProvenanceRow()
    {
        var employeeId = _harness.SeedEmployee();

        // StartDate <= today -> already started under the repo's own
        // convention (EmployeeLeaveService: today >= leave.StartDate).
        var regular = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            Today.AddDays(-2),
            Today.AddDays(4),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 6);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(1)));

        Assert.True(create.Success, create.Message);

        var reloaded = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == regular.Id);
        Assert.Equal(LeaveStatus.Approved, reloaded.Status);
        // No write at all: untouched audit columns prove it.
        Assert.Null(reloaded.ModifiedBy);
        Assert.Null(reloaded.ModifiedOn);

        var snapshot = await _harness.SnapshotStore.GetAsync(
            create.Data!.Id);

        Assert.NotNull(snapshot);
        Assert.Empty(snapshot!.Cancellations);
    }

    // ------------------------------------------------------------------
    // 3. Cancel restores only this operation's leaves; an independently
    //    cancelled regular leave stays Cancelled (D1.4 / D1.5, matrix B6)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Cancel_ReactivatesOnlyLeavesCancelledByThisOperation_IndependentCancelledLeafUntouched()
    {
        var employeeId = _harness.SeedEmployee();

        var specialStart = Today.AddDays(10);

        var leafCancelledByOperation = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            specialStart.AddDays(1),
            specialStart.AddDays(3),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var leafCancelledIndependently = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            specialStart.AddDays(4),
            specialStart.AddDays(6),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        // Simulate an independent cancellation BEFORE the special create
        // (e.g. employee-initiated): it must never be revived by D1.
        leafCancelledIndependently.Status = LeaveStatus.Cancelled;
        _harness.Context.SaveChanges();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                specialStart));

        Assert.True(create.Success, create.Message);
        Assert.NotNull(create.Data);

        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == leafCancelledByOperation.Id).Status);
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == leafCancelledIndependently.Id).Status);

        var snapshot = await _harness.SnapshotStore.GetAsync(
            create.Data!.Id);

        Assert.NotNull(snapshot);
        Assert.Single(snapshot!.Cancellations);
        Assert.Equal(
            leafCancelledByOperation.Id,
            snapshot.Cancellations.Single().EmployeeLeaveId);

        var cancel = await _harness.Service.CancelAsync(
            create.Data.Id,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // The operation's own leaf is restored to its prior status ...
        Assert.Equal(
            LeaveStatus.Approved,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == leafCancelledByOperation.Id).Status);

        // ... the leaf cancelled by another cause is never restored.
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == leafCancelledIndependently.Id).Status);
    }

    // ------------------------------------------------------------------
    // 4. Second cancel fails on the existing state guard, no further
    //    status/balance changes (repeated-cancel safety)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Cancel_Twice_SecondFails_AndCausesNoFurtherStatusOrBalanceChanges()
    {
        var employeeId = _harness.SeedEmployee();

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

        var regular = _harness.SeedApprovedLeave(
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
                start.AddDays(1)));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        // Apply: 2 overlapping Annual days restored (Q14) and the
        // not-started regular leaf cancelled with provenance.
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, start.Year).UsedDays);
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == regular.Id).Status);

        var firstCancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(firstCancel.Success, firstCancel.Message);

        var balanceAfterFirst = _harness.GetBalance(
            employeeId, LeaveType.Annual, start.Year).UsedDays;
        var leafAfterFirst = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == regular.Id).Status;
        var specialAfterFirst = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == specialLeaveId).Status;

        Assert.Equal(3, balanceAfterFirst);
        Assert.Equal(LeaveStatus.Approved, leafAfterFirst);
        Assert.Equal(SpecialLeaveStatus.Cancelled, specialAfterFirst);

        var snapshotAfterFirst = await _harness.SnapshotStore.GetAsync(
            specialLeaveId);
        Assert.NotNull(snapshotAfterFirst);
        var cancellationCountAfterFirst =
            snapshotAfterFirst!.Cancellations.Count;

        var secondCancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.False(secondCancel.Success);
        Assert.Contains("Only approved requests", secondCancel.Message);

        // Zero further changes: balances, both statuses and the provenance
        // rows are exactly as after the first cancel.
        Assert.Equal(balanceAfterFirst, _harness.GetBalance(
            employeeId, LeaveType.Annual, start.Year).UsedDays);
        Assert.Equal(leafAfterFirst, _harness.Context.EmployeeLeaves
            .Single(x => x.Id == regular.Id).Status);
        Assert.Equal(specialAfterFirst, _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == specialLeaveId).Status);

        var snapshotAfterSecond = await _harness.SnapshotStore.GetAsync(
            specialLeaveId);
        Assert.NotNull(snapshotAfterSecond);
        Assert.Equal(
            cancellationCountAfterFirst,
            snapshotAfterSecond!.Cancellations.Count);
    }

    // ------------------------------------------------------------------
    // 5. No attendance mutation across create + cancel (D1.7 / D5)
    // ------------------------------------------------------------------

    [Fact]
    public async Task CreateAndCancel_NeverModifyAttendanceRecords()
    {
        var employeeId = _harness.SeedEmployee();

        var seededOn = new DateTime(
            2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var attendance = new AttendanceRecord
        {
            EmployeeId = employeeId,
            Date = Today.AddDays(1),
            WorkedMinutes = 480,
            ExpectedMinutes = 480,
            LateMinutes = 5,
            EarlyLeaveMinutes = 0,
            LostTimeMinutes = 5,
            Status = AttendanceStatus.PartialAttendance,
            IsMissingCheckIn = false,
            IsMissingCheckOut = false,
            HasPermission = true,
            Notes = "seeded before special leave operations",
            CreatedOn = seededOn,
            CreatedBy = "attendance-seed"
        };

        _harness.Context.AttendanceRecords.Add(attendance);
        _harness.Context.SaveChanges();

        var countBefore =
            _harness.Context.AttendanceRecords.Count();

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
                regularStart.AddDays(1)));

        Assert.True(create.Success, create.Message);
        Assert.NotNull(create.Data);

        var cancel = await _harness.Service.CancelAsync(
            create.Data!.Id,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // The regular leave went Cancelled -> Approved across the cycle,
        // proving create and cancel really ran against this fixture.
        Assert.Equal(
            LeaveStatus.Approved,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == regular.Id).Status);

        // Attendance rows: same count, byte-identical content.
        Assert.Equal(
            countBefore,
            _harness.Context.AttendanceRecords.Count());

        var reloaded = _harness.Context.AttendanceRecords
            .Single(x => x.Id == attendance.Id);

        Assert.Equal(attendance.Id, reloaded.Id);
        Assert.Equal(attendance.EmployeeId, reloaded.EmployeeId);
        Assert.Equal(attendance.Date, reloaded.Date);
        Assert.Equal(attendance.Status, reloaded.Status);
        Assert.Equal(attendance.WorkedMinutes, reloaded.WorkedMinutes);
        Assert.Equal(attendance.ExpectedMinutes, reloaded.ExpectedMinutes);
        Assert.Equal(attendance.LateMinutes, reloaded.LateMinutes);
        Assert.Equal(attendance.EarlyLeaveMinutes, reloaded.EarlyLeaveMinutes);
        Assert.Equal(attendance.LostTimeMinutes, reloaded.LostTimeMinutes);
        Assert.Equal(attendance.IsMissingCheckIn, reloaded.IsMissingCheckIn);
        Assert.Equal(attendance.IsMissingCheckOut, reloaded.IsMissingCheckOut);
        Assert.Equal(attendance.HasPermission, reloaded.HasPermission);
        Assert.Equal(attendance.Notes, reloaded.Notes);
        Assert.Equal(attendance.CreatedOn, reloaded.CreatedOn);
        Assert.Equal(attendance.CreatedBy, reloaded.CreatedBy);
        Assert.Equal(attendance.ModifiedOn, reloaded.ModifiedOn);
        Assert.Equal(attendance.ModifiedBy, reloaded.ModifiedBy);
        Assert.Equal(attendance.IsActive, reloaded.IsActive);
        Assert.Equal(attendance.IsDeleted, reloaded.IsDeleted);
    }

    // ------------------------------------------------------------------
    // 6. Q1/Q4/Q14 balance arithmetic preserved with the wiring in place
    //    (Window 2 worked example shape) + leaves restored on cancel
    // ------------------------------------------------------------------

    [Fact]
    public async Task BalanceAndQ14Arithmetic_Preserved_WithCancellationWiring()
    {
        var employeeId = _harness.SeedEmployee();

        // Worked-example layout, relative to today: Annual spans three
        // working days with no Friday; Sick follows (its 3-day counter
        // fills the non-Friday pool dates); the 7-day Bereavement special
        // starts one day after the Annual start -> 2 overlapping Annual
        // days + 3 overlapping Sick days.
        var annualStart = Today.AddDays(10);
        while (annualStart.DayOfWeek is DayOfWeek.Wednesday
            or DayOfWeek.Thursday
            or DayOfWeek.Friday)
        {
            annualStart = annualStart.AddDays(1);
        }

        var year = annualStart.Year;

        _harness.SeedBalance(employeeId, LeaveType.Annual, year, usedDays: 3);
        _harness.SeedBalance(employeeId, LeaveType.Sick, year, usedDays: 3);

        var annualLeave = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            annualStart,
            annualStart.AddDays(2),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        var sickLeave = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Sick,
            annualStart.AddDays(3),
            annualStart.AddDays(6),
            annualDays: 0,
            sickDays: 3,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 4);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                annualStart.AddDays(1)));

        Assert.True(create.Success, create.Message);
        var specialLeaveId = create.Data!.Id;

        var snapshot = await _harness.SnapshotStore.GetAsync(
            specialLeaveId);

        Assert.NotNull(snapshot);

        // Q14 distribution and Q4 recorded impacts - unchanged by D1.
        var annualOverlap = snapshot!.Overlaps.Single(
            x => x.EmployeeLeaveId == annualLeave.Id);
        Assert.Equal(LeaveType.Annual, annualOverlap.LeaveType);
        Assert.Equal(2, annualOverlap.Days);

        var sickOverlap = snapshot.Overlaps.Single(
            x => x.EmployeeLeaveId == sickLeave.Id);
        Assert.Equal(LeaveType.Sick, sickOverlap.LeaveType);
        Assert.Equal(3, sickOverlap.Days);

        Assert.Equal(2, snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Annual).RestoredDays);
        Assert.Equal(3, snapshot.BalanceImpacts.Single(
            x => x.LeaveType == LeaveType.Sick).RestoredDays);

        // Balances restored exactly as before the wiring (3 -> 1, 3 -> 0).
        Assert.Equal(1, _harness.GetBalance(
            employeeId, LeaveType.Annual, year).UsedDays);
        Assert.Equal(0, _harness.GetBalance(
            employeeId, LeaveType.Sick, year).UsedDays);

        // D1 additionally cancelled both not-started regular leaves ...
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == annualLeave.Id).Status);
        Assert.Equal(
            LeaveStatus.Cancelled,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == sickLeave.Id).Status);
        Assert.Equal(2, snapshot.Cancellations.Count);
        Assert.All(
            snapshot.Cancellations,
            x => Assert.Equal(LeaveStatus.Approved, x.PriorStatus));

        var cancel = await _harness.Service.CancelAsync(
            specialLeaveId,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);

        // Q4 exact re-deduction back to the original 3 + 3 (Q14), and the
        // cancelled regular leaves reactivated to their prior status.
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Annual, year).UsedDays);
        Assert.Equal(3, _harness.GetBalance(
            employeeId, LeaveType.Sick, year).UsedDays);

        Assert.Equal(
            LeaveStatus.Approved,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == annualLeave.Id).Status);
        Assert.Equal(
            LeaveStatus.Approved,
            _harness.Context.EmployeeLeaves
                .Single(x => x.Id == sickLeave.Id).Status);
    }

    // ------------------------------------------------------------------
    // 7. Boundary: a regular leave starting TODAY is not cancelled
    //    (inclusive started-guard convention; see report section 3.1)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Create_OverRegularLeaveStartingToday_DoesNotCancelIt()
    {
        var employeeId = _harness.SeedEmployee();

        var regular = _harness.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            Today,
            Today.AddDays(4),
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 5);

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(1)));

        Assert.True(create.Success, create.Message);

        var reloaded = _harness.Context.EmployeeLeaves
            .Single(x => x.Id == regular.Id);
        Assert.Equal(LeaveStatus.Approved, reloaded.Status);
        Assert.Null(reloaded.ModifiedBy);
        Assert.Null(reloaded.ModifiedOn);

        var snapshot = await _harness.SnapshotStore.GetAsync(
            create.Data!.Id);

        Assert.NotNull(snapshot);
        Assert.Empty(snapshot!.Cancellations);
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string? UserId { get; set; }
        public string? UserName { get; set; }
        public bool IsAuthenticated { get; set; } = true;
    }
}
