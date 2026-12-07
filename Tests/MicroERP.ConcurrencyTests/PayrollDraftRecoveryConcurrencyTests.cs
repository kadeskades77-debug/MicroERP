using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.ConcurrencyTests;

// =========================================================
// P2 Stage 2 - Draft Recovery / ClosePeriod concurrency protocol
// on a REAL SQL Server (LocalDB). InMemory cannot prove any of
// this: it has no row locks and its transactions are ignored.
//
// The protocol under test: recovery validates the PayrollPeriod
// status INSIDE its transaction under a period-row UPDLOCK +
// HOLDLOCK (PayrollStatusLock.ReadPeriodAsync), and
// ClosePeriodAsync takes the SAME lock as its first
// in-transaction statement. Update locks are mutually exclusive,
// so the two serialize on the period status transition.
//
//  * CloseCommitsFirst... - end-to-end business guarantee: a
//    period Closed before recovery reaches its protected
//    execution point makes recovery REJECT inside its own
//    transaction - no mutation, a surviving Rejected audit row,
//    no success audit.
//
//  * HeldPeriodLock_BlocksClose... - protocol proof: Close's
//    FIRST statement requests the period lock, so it cannot make
//    any progress (not even its audit write) while the lock is
//    held elsewhere.
//
//  * HeldPeriodLock_BlocksRecovery... - protocol proof:
//    recovery's FIRST in-transaction statement requests the
//    period lock, so it blocks BEFORE touching any payroll row.
//
//  * RecoveryInFlight_BlocksClose... - end-to-end reverse
//    interleaving: while recovery holds its locks mid-flight,
//    Close cannot complete; after recovery commits, Close fails
//    the all-Paid gate and the period stays Open.
//
// Probe queries run under a 5s cancellation token so a broken
// implementation fails the test cleanly instead of hanging the
// suite on an unexpected lock wait.
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollDraftRecoveryConcurrencyTests
    : IClassFixture<TestEnvironment>
{
    private static readonly TimeSpan GateTimeout =
        TimeSpan.FromSeconds(30);

    private readonly TestEnvironment _environment;

    public PayrollDraftRecoveryConcurrencyTests(
        TestEnvironment environment)
    {
        _environment = environment;
    }

    // =========================================================
    // T1 - Close commits first: recovery must reject
    // =========================================================

    [Fact]
    public async Task
        CloseCommitsFirst_ThenRecovery_IsRejected_WithNoMutation()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedPeriodAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 5,
            PayrollStatus.Paid);

        await using var closeActor = _environment.CreateActor();
        await using var recoveryActor = _environment.CreateActor();

        var closeAudit =
            new AuditService(
                closeActor.Context,
                new HttpContextAccessor(),
                new FixedCurrentUser(
                    seed.AuditUserId,
                    seed.AuditUserName));

        // Close parks INSIDE its transaction, after taking the
        // period lock and BEFORE writing anything - the gate sits
        // ahead of the real audit write.
        var closeGate =
            new GatedAuditService(closeAudit, "Close");

        var closeService =
            CreateService(closeActor.Context, closeGate);

        var recoveryService =
            CreateService(
                recoveryActor.Context,
                new AuditService(
                    recoveryActor.Context,
                    new HttpContextAccessor(),
                    new FixedCurrentUser(
                        seed.AuditUserId,
                        seed.AuditUserName)));

        try
        {
            var closeTask = Task.Run(
                () => closeService.ClosePeriodAsync(
                    seed.PeriodId,
                    CancellationToken.None));

            await closeGate.Reached.WaitAsync(GateTimeout);

            var recoveryTask = Task.Run(
                () => recoveryService.RecoverDraftsAsync(
                    seed.PeriodId,
                    CancellationToken.None));

            await Task.Delay(1000);

            Assert.False(
                recoveryTask.IsCompleted,
                "Recovery must block on the period row lock held " +
                "by the in-flight Close before it can validate " +
                "the period status.");

            // Nothing has been written yet on either side.
            await using var during = _environment.CreateActor();

            var periodDuring =
                await ProbeAsync(
                    ct => during.Context.PayrollPeriods
                        .AsNoTracking()
                        .SingleAsync(
                            x => x.Id == seed.PeriodId,
                            ct),
                    "period row during Close gate");

            Assert.Equal(
                PayrollPeriodStatus.Open,
                periodDuring.Status);

            var payrollsDuring =
                await ProbeAsync(
                    ct => during.Context.Payrolls
                        .AsNoTracking()
                        .Where(x =>
                            x.PayrollPeriodId == seed.PeriodId)
                        .ToListAsync(ct),
                    "payroll rows during Close gate");

            Assert.Equal(2, payrollsDuring.Count);
            Assert.All(
                payrollsDuring,
                x => Assert.Equal(PayrollStatus.Paid, x.Status));

            var periodKey = seed.PeriodId.ToString();

            Assert.Equal(
                0,
                await ProbeAsync(
                    ct => during.Context.AuditLogs
                        .AsNoTracking()
                        .CountAsync(
                            x =>
                                x.Action == "Close" &&
                                x.EntityId == periodKey,
                            ct),
                    "Close audit row during Close gate"));

            Assert.Equal(
                0,
                await ProbeAsync(
                    ct => during.Context.AuditLogs
                        .AsNoTracking()
                        .CountAsync(
                            x =>
                                x.Action ==
                                    "Recover Payroll Drafts" &&
                                x.EntityId == periodKey,
                            ct),
                    "recovery audit row during Close gate"));

            closeGate.Release();

            var closeOutcome =
                await closeTask.WaitAsync(GateTimeout);

            Assert.True(
                closeOutcome.Success,
                closeOutcome.Message);

            var recoveryOutcome =
                await recoveryTask.WaitAsync(GateTimeout);

            Assert.False(recoveryOutcome.Success);
            Assert.Equal(
                "Payroll period is closed.",
                recoveryOutcome.Message);

            await using var verify = _environment.CreateActor();

            var period = await verify.Context.PayrollPeriods
                .AsNoTracking()
                .SingleAsync(x => x.Id == seed.PeriodId);

            Assert.Equal(
                PayrollPeriodStatus.Closed,
                period.Status);
            Assert.NotNull(period.ClosedOn);

            var payrolls = await verify.Context.Payrolls
                .AsNoTracking()
                .Where(x => x.PayrollPeriodId == seed.PeriodId)
                .ToListAsync();

            Assert.Equal(2, payrolls.Count);
            Assert.All(
                payrolls,
                x => Assert.Equal(PayrollStatus.Paid, x.Status));

            // Exactly one rejected audit row - written AFTER the
            // rolled back transaction was disposed, so it
            // survived - and NO success audit row.
            var recoveryAudits = await verify.Context.AuditLogs
                .AsNoTracking()
                .Where(x =>
                    x.Action == "Recover Payroll Drafts" &&
                    x.EntityId == periodKey)
                .ToListAsync();

            var rejected = Assert.Single(recoveryAudits);

            Assert.NotNull(rejected.NewValues);

            using (var document =
                JsonDocument.Parse(rejected.NewValues!))
            {
                var payload = document.RootElement;

                Assert.Equal(
                    "Rejected",
                    payload.GetProperty("Outcome").GetString());
                Assert.False(
                    payload.GetProperty("Modified")
                        .GetBoolean());
                Assert.Contains(
                    "Payroll period is closed.",
                    payload.GetProperty("Reason").GetString());
                Assert.Equal(
                    "5/2027",
                    payload.GetProperty("Period").GetString());
            }

            Assert.Equal(
                1,
                await verify.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(x =>
                        x.Action == "Close" &&
                        x.EntityId == periodKey));
        }
        finally
        {
            closeGate.Release();
        }
    }

    // =========================================================
    // T2 - Close's first statement is the period lock
    // =========================================================

    [Fact]
    public async Task
        PeriodRowLockHeldExternally_BlocksClose_UntilReleased()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedPeriodAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 6,
            PayrollStatus.Paid);

        await using var lockActor = _environment.CreateActor();
        await using var closeActor = _environment.CreateActor();

        // Stand in for a competing transaction: hold the very
        // same period-row lock both protocol participants take.
        await using var transaction =
            await lockActor.Context.Database
                .BeginTransactionAsync(CancellationToken.None);

        var held = await PayrollStatusLock.ReadPeriodAsync(
            lockActor.Context,
            seed.PeriodId,
            forUpdate: true,
            CancellationToken.None);

        Assert.NotNull(held);
        Assert.Equal(seed.PeriodId, held.Id);
        Assert.Equal(
            (int)PayrollPeriodStatus.Open,
            held.Status);

        var closeService =
            CreateService(
                closeActor.Context,
                new AuditService(
                    closeActor.Context,
                    new HttpContextAccessor(),
                    new FixedCurrentUser(
                        seed.AuditUserId,
                        seed.AuditUserName)));

        var closeTask = Task.Run(
            () => closeService.ClosePeriodAsync(
                seed.PeriodId,
                CancellationToken.None));

        await Task.Delay(2500);

        Assert.False(
            closeTask.IsCompleted,
            "Close must block on the period row lock before it " +
            "can validate the period status or write its audit.");

        // Probes are token-bounded: an implementation that wrote
        // anything before taking the lock would make them time
        // out and fail the test instead of hanging the suite.
        await using var probe = _environment.CreateActor();

        var periodKey = seed.PeriodId.ToString();

        var periodDuring =
            await ProbeAsync(
                ct => probe.Context.PayrollPeriods
                    .AsNoTracking()
                    .SingleAsync(
                        x => x.Id == seed.PeriodId,
                        ct),
                "period row while Close is lock-blocked");

        Assert.Equal(
            PayrollPeriodStatus.Open,
            periodDuring.Status);

        Assert.Equal(
            0,
            await ProbeAsync(
                ct => probe.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(
                        x =>
                            x.Action == "Close" &&
                            x.EntityId == periodKey,
                        ct),
                "Close audit row while Close is lock-blocked"));

        await transaction.RollbackAsync();

        var outcome =
            await closeTask.WaitAsync(GateTimeout);

        Assert.True(outcome.Success, outcome.Message);

        await using var verify = _environment.CreateActor();

        var period = await verify.Context.PayrollPeriods
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PeriodId);

        Assert.Equal(
            PayrollPeriodStatus.Closed,
            period.Status);
        Assert.NotNull(period.ClosedOn);

        Assert.Equal(
            1,
            await verify.Context.AuditLogs
                .AsNoTracking()
                .CountAsync(x =>
                    x.Action == "Close" &&
                    x.EntityId == periodKey));
    }

    // =========================================================
    // T3 - Recovery's first in-transaction statement is the
    // period lock: it blocks BEFORE touching any payroll row
    // =========================================================

    [Fact]
    public async Task
        PeriodRowLockHeldExternally_BlocksRecovery_UntilReleased()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedPeriodAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 7,
            PayrollStatus.Draft);

        await using var lockActor = _environment.CreateActor();
        await using var recoveryActor =
            _environment.CreateActor();

        await using var transaction =
            await lockActor.Context.Database
                .BeginTransactionAsync(CancellationToken.None);

        var held = await PayrollStatusLock.ReadPeriodAsync(
            lockActor.Context,
            seed.PeriodId,
            forUpdate: true,
            CancellationToken.None);

        Assert.NotNull(held);
        Assert.Equal(seed.PeriodId, held.Id);

        var recoveryService =
            CreateService(
                recoveryActor.Context,
                new AuditService(
                    recoveryActor.Context,
                    new HttpContextAccessor(),
                    new FixedCurrentUser(
                        seed.AuditUserId,
                        seed.AuditUserName)));

        var recoveryTask = Task.Run(
            () => recoveryService.RecoverDraftsAsync(
                seed.PeriodId,
                CancellationToken.None));

        await Task.Delay(2500);

        Assert.False(
            recoveryTask.IsCompleted,
            "Recovery must block on the period row lock before " +
            "it can validate the period status or touch any " +
            "payroll row.");

        await using var probe = _environment.CreateActor();

        // No payroll row was mutated: recovery is stuck at the
        // period lock, ahead of the payroll phase.
        var payrollsDuring =
            await ProbeAsync(
                ct => probe.Context.Payrolls
                    .AsNoTracking()
                    .Where(x =>
                        x.PayrollPeriodId == seed.PeriodId)
                    .ToListAsync(ct),
                "payroll rows while recovery is lock-blocked");

        Assert.Equal(2, payrollsDuring.Count);
        Assert.All(
            payrollsDuring,
            x => Assert.Equal(PayrollStatus.Draft, x.Status));

        var periodKey = seed.PeriodId.ToString();

        Assert.Equal(
            0,
            await ProbeAsync(
                ct => probe.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(
                        x =>
                            x.Action ==
                                "Recover Payroll Drafts" &&
                            x.EntityId == periodKey,
                        ct),
                "recovery audit row while recovery is " +
                "lock-blocked"));

        await transaction.RollbackAsync();

        var outcome =
            await recoveryTask.WaitAsync(GateTimeout);

        Assert.True(outcome.Success, outcome.Message);
        Assert.Equal(2, outcome.Data);

        await using var verify = _environment.CreateActor();

        var payrolls = await verify.Context.Payrolls
            .AsNoTracking()
            .Where(x => x.PayrollPeriodId == seed.PeriodId)
            .ToListAsync();

        Assert.Equal(2, payrolls.Count);
        Assert.All(
            payrolls,
            x => Assert.Equal(
                PayrollStatus.Calculated,
                x.Status));

        var recoveryAudits = await verify.Context.AuditLogs
            .AsNoTracking()
            .Where(x =>
                x.Action == "Recover Payroll Drafts" &&
                x.EntityId == periodKey)
            .ToListAsync();

        var success = Assert.Single(recoveryAudits);

        Assert.NotNull(success.NewValues);

        using (var document =
            JsonDocument.Parse(success.NewValues!))
        {
            var payload = document.RootElement;

            Assert.Equal(
                "Success",
                payload.GetProperty("Outcome").GetString());
            Assert.Equal(
                2,
                payload.GetProperty("RecoveredCount")
                    .GetInt32());
        }
    }

    // =========================================================
    // T4 - Recovery in flight blocks Close; Close then fails
    // the all-Paid gate after recovery commits
    // =========================================================

    [Fact]
    public async Task
        RecoveryInFlight_BlocksClose_ThenCloseFailsNotAllPaid()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedPeriodAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 8,
            PayrollStatus.Draft);

        await using var recoveryActor =
            _environment.CreateActor();
        await using var closeActor = _environment.CreateActor();

        // Recovery parks INSIDE its transaction - period lock
        // and payroll locks held, status flips flushed - right
        // before its success audit write.
        var recoveryGate =
            new GatedAuditService(
                new AuditService(
                    recoveryActor.Context,
                    new HttpContextAccessor(),
                    new FixedCurrentUser(
                        seed.AuditUserId,
                        seed.AuditUserName)),
                "Recover Payroll Drafts");

        var recoveryService =
            CreateService(recoveryActor.Context, recoveryGate);

        var closeService =
            CreateService(
                closeActor.Context,
                new AuditService(
                    closeActor.Context,
                    new HttpContextAccessor(),
                    new FixedCurrentUser(
                        seed.AuditUserId,
                        seed.AuditUserName)));

        try
        {
            var recoveryTask = Task.Run(
                () => recoveryService.RecoverDraftsAsync(
                    seed.PeriodId,
                    CancellationToken.None));

            await recoveryGate.Reached.WaitAsync(GateTimeout);

            var closeTask = Task.Run(
                () => closeService.ClosePeriodAsync(
                    seed.PeriodId,
                    CancellationToken.None));

            await Task.Delay(1000);

            Assert.False(
                closeTask.IsCompleted,
                "Close must not complete while recovery holds " +
                "the period lock mid-flight.");

            // The period row is readable (S is compatible with
            // recovery's U) but must still be Open, and Close
            // must not have written anything yet. The payroll
            // rows are deliberately NOT probed: recovery holds
            // uncommitted X locks on them, so a plain read would
            // legitimately block.
            await using var during = _environment.CreateActor();

            var periodDuring =
                await ProbeAsync(
                    ct => during.Context.PayrollPeriods
                        .AsNoTracking()
                        .SingleAsync(
                            x => x.Id == seed.PeriodId,
                            ct),
                    "period row during recovery gate");

            Assert.Equal(
                PayrollPeriodStatus.Open,
                periodDuring.Status);

            Assert.Equal(
                0,
                await ProbeAsync(
                    ct => during.Context.AuditLogs
                        .AsNoTracking()
                        .CountAsync(
                            x =>
                                x.Action == "Close" &&
                                x.EntityId ==
                                    seed.PeriodId.ToString(),
                            ct),
                    "Close audit row during recovery gate"));

            recoveryGate.Release();

            var recoveryOutcome =
                await recoveryTask.WaitAsync(GateTimeout);

            Assert.True(
                recoveryOutcome.Success,
                recoveryOutcome.Message);
            Assert.Equal(2, recoveryOutcome.Data);

            var closeOutcome =
                await closeTask.WaitAsync(GateTimeout);

            Assert.False(closeOutcome.Success);
            Assert.Contains(
                "All payrolls must be paid",
                closeOutcome.Message);

            await using var verify = _environment.CreateActor();

            var period = await verify.Context.PayrollPeriods
                .AsNoTracking()
                .SingleAsync(x => x.Id == seed.PeriodId);

            // Close failed before mutating anything.
            Assert.Equal(
                PayrollPeriodStatus.Open,
                period.Status);
            Assert.Null(period.ClosedOn);

            var payrolls = await verify.Context.Payrolls
                .AsNoTracking()
                .Where(x => x.PayrollPeriodId == seed.PeriodId)
                .ToListAsync();

            Assert.Equal(2, payrolls.Count);
            Assert.All(
                payrolls,
                x => Assert.Equal(
                    PayrollStatus.Calculated,
                    x.Status));

            var periodKey = seed.PeriodId.ToString();

            Assert.Equal(
                1,
                await verify.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(x =>
                        x.Action ==
                            "Recover Payroll Drafts" &&
                        x.EntityId == periodKey));

            Assert.Equal(
                0,
                await verify.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(x =>
                        x.Action == "Close" &&
                        x.EntityId == periodKey));
        }
        finally
        {
            recoveryGate.Release();
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static PayrollService CreateService(
        ApplicationDbContext context,
        IAuditService audit) =>
        new(
            context,
            new PayrollCalculator(),
            new AttendancePayrollCalculator(context),
            new UnpaidLeavePayrollCalculator(context),
            audit,
            new OvertimeCalculationService(context));

    // A probe must never hang the suite: if the system under
    // test holds an unexpected lock, fail with a clear message
    // after a short budget instead of waiting forever.
    private static async Task<T> ProbeAsync<T>(
        Func<CancellationToken, Task<T>> query,
        string description)
    {
        using var cts =
            new CancellationTokenSource(
                TimeSpan.FromSeconds(5));

        try
        {
            return await query(cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"Probe timed out waiting for locks: " +
                $"{description}. The operation under test " +
                "wrote or locked something before acquiring " +
                "the period row lock, or failed to take it.");
        }
    }

    private sealed record RecoverySeed(
        int PeriodId,
        List<int> PayrollIds,
        string AuditUserId,
        string AuditUserName);

    // Each fact owns its own (Year, Month): PayrollPeriods
    // carries a unique index and the class fixture database is
    // shared by every fact in this class.
    private static async Task<RecoverySeed> SeedPeriodAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month,
        PayrollStatus payrollStatus)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(
                year,
                month,
                DateTime.DaysInMonth(year, month)),
        };

        context.PayrollPeriods.Add(period);
        await context.SaveChangesAsync();

        var department = await SeedHelper.CreateDepartmentAsync(
            context,
            tag);

        var payrollIds = new List<int>();

        for (var n = 0; n < 2; n++)
        {
            var employee = await SeedHelper.CreateEmployeeAsync(
                context,
                department,
                null,
                n == 0 ? tag : $"{tag}b");

            var payroll = new Payroll
            {
                EmployeeId = employee.Id,
                PayrollPeriodId = period.Id,
                Status = payrollStatus,
                GrossSalary = 9000m,
                TotalAllowances = 0m,
                TotalDeductions = 0m,
                NetSalary = 9000m,
                BankName = "Test Bank",
                BankAccountNumber = $"ACC-{tag}-{n}",
            };

            context.Payrolls.Add(payroll);
            await context.SaveChangesAsync();

            payrollIds.Add(payroll.Id);
        }

        // Dedicated audit actor: every audit row written by
        // either service must satisfy the AuditLog ->
        // ApplicationUser foreign key.
        var auditUser = await SeedHelper.CreateUserAsync(
            context,
            $"{tag}aud");

        return new RecoverySeed(
            period.Id,
            payrollIds,
            auditUser.Id,
            auditUser.UserName!);
    }

    // =========================================================
    // Gates a single audit action: signals Reached at entry,
    // then waits for Release BEFORE delegating to the real
    // audit service - so the gated operation is parked inside
    // its open transaction without having written anything.
    // Release is idempotent; awaiting a released gate returns
    // immediately.
    // =========================================================
    private sealed class GatedAuditService : IAuditService
    {
        private readonly IAuditService _inner;

        private readonly string _gatedAction;

        private readonly TaskCompletionSource _reached =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public GatedAuditService(
            IAuditService inner,
            string gatedAction)
        {
            _inner = inner;
            _gatedAction = gatedAction;
        }

        public Task Reached => _reached.Task;

        public void Release() => _release.TrySetResult();

        public async Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            if (string.Equals(
                    action,
                    _gatedAction,
                    StringComparison.Ordinal))
            {
                _reached.TrySetResult();

                await _release.Task.WaitAsync(cancellationToken);
            }

            await _inner.LogAsync(
                action,
                entityName,
                entityId,
                oldValues,
                newValues,
                cancellationToken);
        }

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            _inner.GetAllAsync(dto);

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(
            int id) =>
            _inner.GetByIdAsync(id);

        public Task<Result<PagedResult<AuditLogDto>>>
            GetByEmployeeIdAsync(
                int employeeId,
                int pageNumber = 1,
                int pageSize = 20) =>
            _inner.GetByEmployeeIdAsync(
                employeeId,
                pageNumber,
                pageSize);

        public Task<Result<PagedResult<AuditLogDto>>>
            GetByUserIdAsync(
                string userId,
                int pageNumber = 1,
                int pageSize = 20,
                CancellationToken cancellationToken = default) =>
            _inner.GetByUserIdAsync(
                userId,
                pageNumber,
                pageSize,
                cancellationToken);
    }

    // =========================================================
    // Fixed actor, pointing at a pre-seeded user account so
    // audit inserts satisfy the AuditLog -> ApplicationUser FK.
    // =========================================================
    private sealed class FixedCurrentUser
        : ICurrentUserService
    {
        public FixedCurrentUser(string userId, string userName)
        {
            UserId = userId;
            UserName = userName;
        }

        public string UserId { get; }

        public string UserName { get; }

        public bool IsAuthenticated => true;
    }
}
