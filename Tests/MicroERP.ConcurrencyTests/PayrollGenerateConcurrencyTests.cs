using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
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
// P1 - Payroll Generate / Regenerate transaction safety on a REAL
// SQL Server (LocalDB). InMemory cannot prove any of this because its
// ignored transactions never roll anything back.
//
//  * GeneratePayroll_RebuildFailure... proves the whole reset / rebuild
//    / audit sequence is one transaction: a failure mid-rebuild leaves
//    the original Payroll row and its items exactly as they were.
//
//  * RegenerationPeriodLock... proves the period wide UPDLOCK taken by
//    PayrollStatusLock serializes a concurrent Approve, so the status
//    gate cannot be invalidated between validation and deletion.
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollGenerateConcurrencyTests : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    public PayrollGenerateConcurrencyTests(TestEnvironment environment)
    {
        _environment = environment;
    }

    // =========================================================
    // Real rollback
    // =========================================================

    [Fact]
    public async Task GeneratePayroll_RebuildFailure_RollsBackResetAndLeavesRowUntouched()
    {
        await using var setup = _environment.CreateActor();

        // Deliberately NOT seeding a default PayrollPolicy: the
        // attendance calculator throws only after ResetPayrollAsync has
        // already flushed the DELETE inside the transaction.
        //
        // Each fact owns its own (Year, Month): PayrollPeriods carries a
        // unique index and the class fixture database is shared.
        //
        // 2027-09 (not the original 2026-10): the approved Stage-1
        // Regenerate deadline for 2026-10 was 2026-11-30, so the run
        // would be rejected by the deadline check before ever reaching
        // the calculator throw this fact exists to prove.
        var seed = await SeedGenerateDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 9);

        await using var actor = _environment.CreateActor();
        var service = CreateService(actor.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GeneratePayrollAsync(
                seed.PeriodId,
                CancellationToken.None));

        await using var verify = _environment.CreateActor();

        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Calculated, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);
        Assert.Equal(2, payroll.PayrollItems.Count);

        Assert.Equal(
            2,
            await verify.Context.PayrollItems
                .CountAsync(x => x.PayrollId == seed.PayrollId));

        Assert.Equal(
            seed.ItemIds.OrderBy(x => x),
            payroll.PayrollItems
                .Select(x => x.Id)
                .OrderBy(x => x));

        Assert.Equal(
            1,
            await verify.Context.Payrolls
                .CountAsync(x => x.PayrollPeriodId == seed.PeriodId));
    }

    // =========================================================
    // Period lock blocks a concurrent Approve
    // =========================================================

    [Fact]
    public async Task RegenerationPeriodLock_SerializesConcurrentApprove()
    {
        await using var setup = _environment.CreateActor();
        var seed = await SeedGenerateDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2026,
            month: 11);

        await using var lockActor = _environment.CreateActor();
        await using var approveActor = _environment.CreateActor();

        // Stand in for the regeneration transaction: acquire the very
        // same period wide row lock GeneratePayrollAsync takes.
        await using var transaction = await lockActor.Context.Database
            .BeginTransactionAsync(CancellationToken.None);

        var locked = await PayrollStatusLock.ReadAsync(
            lockActor.Context,
            seed.PeriodId,
            forUpdate: true,
            CancellationToken.None);

        Assert.Single(locked);
        Assert.Equal(seed.PayrollId, locked[0].Id);

        // A concurrent Approve reads fine (S is compatible with U) but
        // must block on the UPDATE while the regeneration lock is held.
        var approveService = CreateService(approveActor.Context);
        var approveTask = Task.Run(
            () => approveService.ApproveAsync(
                seed.PayrollId,
                seed.ApproverUserId,
                CancellationToken.None));

        // Generous window: a scheduling delay must never be mistaken for
        // lock contention, and the row itself must still be untouched.
        await Task.Delay(2500);

        Assert.False(
            approveTask.IsCompleted,
            "Approve must still be blocked while the regeneration period lock is held.");

        await using var probe = _environment.CreateActor();

        var duringLock = await probe.Context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Calculated, duringLock.Status);

        await transaction.RollbackAsync();

        var outcome = await approveTask.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(outcome.Success, outcome.Message);

        await using var verify = _environment.CreateActor();

        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Approved, payroll.Status);
        Assert.NotNull(payroll.ApprovedOn);
    }

    // =========================================================
    // Issue B - the period row lock is Generate's FIRST lock:
    // a held lock blocks the whole operation before it can
    // derive the mode, validate the period or write anything
    // =========================================================

    [Fact]
    public async Task PeriodRowLockHeldExternally_BlocksGenerate_UntilReleased()
    {
        await using var setup = _environment.CreateActor();

        // Zero-record period (mode Generate), no default
        // PayrollPolicy: after the lock is released the run
        // must reach the attendance calculator, which throws
        // exactly as the P1 rollback fact proves - so this fact
        // never seeds a policy and can never invalidate that
        // fact, whatever the test order is.
        var seed = await SeedZeroRecordGenerateDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 10);

        await using var lockActor = _environment.CreateActor();
        await using var generateActor = _environment.CreateActor();

        // Stand in for a competing transaction: hold the very
        // same period-row lock Close and Draft Recovery take.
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

        var generateService = CreateService(
            generateActor.Context,
            new AuditService(
                generateActor.Context,
                new HttpContextAccessor(),
                new FixedCurrentUser(
                    seed.AuditUserId,
                    seed.AuditUserName)));

        var generateTask = Task.Run(
            () => generateService.GeneratePayrollAsync(
                seed.PeriodId,
                CancellationToken.None));

        await Task.Delay(2500);

        Assert.False(
            generateTask.IsCompleted,
            "Generate must block on the period row lock before " +
            "it can derive the operation mode, validate the " +
            "period or touch any payroll row.");

        // Token-bounded probes: an implementation that wrote or
        // locked anything ahead of the period lock would make
        // them time out and fail cleanly instead of hanging the
        // suite on an unexpected lock wait.
        await using var probe = _environment.CreateActor();
        var periodKey = seed.PeriodId.ToString();

        var payrollsDuring =
            await ProbeAsync(
                ct => probe.Context.Payrolls
                    .AsNoTracking()
                    .Where(x =>
                        x.PayrollPeriodId == seed.PeriodId)
                    .ToListAsync(ct),
                "payroll rows while Generate is lock-blocked");

        Assert.Empty(payrollsDuring);

        Assert.Equal(
            0,
            await ProbeAsync(
                ct => probe.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(
                        x =>
                            x.EntityName == "PayrollPeriod" &&
                            x.EntityId == periodKey,
                        ct),
                "generation audit rows while Generate is " +
                "lock-blocked"));

        await transaction.RollbackAsync();

        // After the release the run proceeds through BOTH
        // locks, the period revalidation, the authoritative
        // mode derivation, every gate and the whole rebuild -
        // and fails only at the missing PayrollPolicy, rolling
        // the transaction back with no payroll rows committed
        // and leaving exactly the technical-failure audit.
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () =>
                await generateTask.WaitAsync(GateTimeout));

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            0,
            await verify.Context.Payrolls
                .AsNoTracking()
                .CountAsync(x =>
                    x.PayrollPeriodId == seed.PeriodId));

        // The exception path must leave exactly ONE technical
        // failure audit (P2 L2): written after the rollback in the
        // outer catch, never a success or rejected-attempt row, and
        // carrying the period identity captured under the lock.
        var audits = await verify.Context.AuditLogs
            .AsNoTracking()
            .Where(x =>
                x.EntityName == "PayrollPeriod" &&
                x.EntityId == periodKey)
            .ToListAsync();

        var audit = Assert.Single(audits);

        Assert.Equal(
            PayrollGenerationReasons.GenerateFailedAction,
            audit.Action);

        using var payload = JsonDocument.Parse(audit.NewValues!);

        Assert.Equal(
            "Generate",
            payload.RootElement.GetProperty("Mode").GetString());
        Assert.Equal(
            "Failed",
            payload.RootElement.GetProperty("Outcome").GetString());
        Assert.Equal(
            typeof(InvalidOperationException).FullName,
            payload.RootElement
                .GetProperty("ExceptionType").GetString());
        Assert.Equal(
            "10/2027",
            payload.RootElement.GetProperty("Period").GetString());
        Assert.False(
            payload.RootElement.GetProperty("Modified").GetBoolean());
    }

    // =========================================================
    // Issue A - the operation mode is derived from the LOCKED
    // period-wide record count: a period closed and populated
    // by a competing transaction while Generate waits on the
    // period lock makes the rejected audit record the
    // authoritative Regenerate mode, never the pre-transaction
    // zero-record reading
    // =========================================================

    [Fact]
    public async Task ConcurrentPeriodClose_RejectedAuditUsesAuthoritativeLockedMode()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedZeroRecordGenerateDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 11);

        await using var lockActor = _environment.CreateActor();
        await using var generateActor = _environment.CreateActor();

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

        var generateService = CreateService(
            generateActor.Context,
            new AuditService(
                generateActor.Context,
                new HttpContextAccessor(),
                new FixedCurrentUser(
                    seed.AuditUserId,
                    seed.AuditUserName)));

        var generateTask = Task.Run(
            () => generateService.GeneratePayrollAsync(
                seed.PeriodId,
                CancellationToken.None));

        // The unlocked preflight has long finished (the period
        // exists, so its only phase-1 check passes - a stale
        // mode derived before the lock would be Generate from
        // these zero records); the request is now parked on the
        // period row lock.
        await Task.Delay(2500);

        Assert.False(
            generateTask.IsCompleted,
            "Generate must block on the period row lock before " +
            "it can revalidate the period or derive the mode.");

        await using var probe = _environment.CreateActor();
        var periodKey = seed.PeriodId.ToString();

        Assert.Empty(
            await ProbeAsync(
                ct => probe.Context.Payrolls
                    .AsNoTracking()
                    .Where(x =>
                        x.PayrollPeriodId == seed.PeriodId)
                    .ToListAsync(ct),
                "payroll rows while Generate is lock-blocked"));

        Assert.Equal(
            0,
            await ProbeAsync(
                ct => probe.Context.AuditLogs
                    .AsNoTracking()
                    .CountAsync(
                        x =>
                            x.EntityName == "PayrollPeriod" &&
                            x.EntityId == periodKey,
                        ct),
                "generation audit rows while Generate is " +
                "lock-blocked"));

        // The competing transaction: close the period AND
        // insert a payroll record, then commit - releasing the
        // period lock Generate is waiting on.
        var racedPeriod = await lockActor.Context.PayrollPeriods
            .SingleAsync(x => x.Id == seed.PeriodId);

        racedPeriod.Status = PayrollPeriodStatus.Closed;

        lockActor.Context.Payrolls.Add(new Payroll
        {
            EmployeeId = seed.EmployeeId,
            PayrollPeriodId = seed.PeriodId,
            Status = PayrollStatus.Calculated,
            GrossSalary = 1234m,
            TotalAllowances = 0m,
            TotalDeductions = 0m,
            NetSalary = 1234m,
            BankName = "Test Bank",
            BankAccountNumber = $"ACC-{seed.PeriodId}",
        });

        await lockActor.Context.SaveChangesAsync(
            CancellationToken.None);

        await transaction.CommitAsync(CancellationToken.None);

        var outcome =
            await generateTask.WaitAsync(GateTimeout);

        Assert.False(outcome.Success);
        Assert.Equal(
            PayrollGenerationReasons.PeriodClosed,
            outcome.Message);

        await using var verify = _environment.CreateActor();

        // No mutation by Generate: the raced-in payroll row
        // stands exactly as the competitor wrote it.
        var payrolls = await verify.Context.Payrolls
            .AsNoTracking()
            .Where(x => x.PayrollPeriodId == seed.PeriodId)
            .ToListAsync();

        var payroll = Assert.Single(payrolls);

        Assert.Equal(1234m, payroll.NetSalary);
        Assert.Equal(PayrollStatus.Calculated, payroll.Status);

        // Exactly ONE rejected audit - written after the rolled
        // back transaction was disposed - carrying the mode
        // derived from the LOCKED record count (Regenerate),
        // never the pre-transaction zero-record reading.
        var audits = await verify.Context.AuditLogs
            .AsNoTracking()
            .Where(x =>
                x.EntityName == "PayrollPeriod" &&
                x.EntityId == periodKey)
            .ToListAsync();

        var rejected = Assert.Single(audits);

        Assert.Equal(
            PayrollGenerationReasons.RegenerateRejectedAction,
            rejected.Action);

        Assert.NotNull(rejected.NewValues);

        using (var document =
            JsonDocument.Parse(rejected.NewValues!))
        {
            var payload = document.RootElement;

            Assert.Equal(
                "Regenerate",
                payload.GetProperty("Mode").GetString());
            Assert.Equal(
                "Rejected",
                payload.GetProperty("Outcome").GetString());
            Assert.False(
                payload.GetProperty("Modified")
                    .GetBoolean());
            Assert.Contains(
                "already closed",
                payload.GetProperty("Reason").GetString());
            Assert.Equal(
                "11/2027",
                payload.GetProperty("Period").GetString());
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static PayrollService CreateService(
        ApplicationDbContext context) =>
        CreateService(context, new NoOpAuditService());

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

    // A blocked operation must never hang the suite: fail with
    // a clear message after a short budget instead.
    private static readonly TimeSpan GateTimeout =
        TimeSpan.FromSeconds(30);

    // Token-bounded probe: if the system under test holds an
    // unexpected lock, fail with a clear message after a short
    // budget instead of waiting forever.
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

    // IX_SalaryComponents_Code is unique and the class fixture database
    // is shared by every fact in this class.
    private static async Task<SalaryComponent> EnsureSalaryComponentAsync(
        ApplicationDbContext context,
        string code,
        string name,
        SalaryComponentType type)
    {
        var existing = await context.SalaryComponents
            .FirstOrDefaultAsync(x => x.Code == code);

        if (existing is not null)
        {
            return existing;
        }

        var component = new SalaryComponent
        {
            NameAr = name,
            NameEn = name,
            Code = code,
            Type = type,
            CalculationType = CalculationType.FixedAmount,
        };

        context.SalaryComponents.Add(component);
        await context.SaveChangesAsync();

        return component;
    }

    private sealed record GenerateSeed(
        int PeriodId,
        int PayrollId,
        int EmployeeId,
        string ApproverUserId,
        List<int> ItemIds);

    private static async Task<GenerateSeed> SeedGenerateDataAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(year, month, 28),
        };

        context.PayrollPeriods.Add(period);
        await context.SaveChangesAsync();

        var department = await SeedHelper.CreateDepartmentAsync(
            context,
            tag);

        var employee = await SeedHelper.CreateEmployeeAsync(
            context,
            department,
            null,
            tag);

        var basic = await EnsureSalaryComponentAsync(
            context,
            SalaryComponentCodes.Basic,
            "Basic Salary",
            SalaryComponentType.Basic);

        await EnsureSalaryComponentAsync(
            context,
            SalaryComponentCodes.Overtime,
            "Overtime",
            SalaryComponentType.Allowance);

        context.EmployeeBankAccounts.Add(new EmployeeBankAccount
        {
            EmployeeId = employee.Id,
            BankName = "Test Bank",
            AccountNumber = $"ACC-{tag}",
            IsPrimary = true,
            IsActive = true,
        });

        context.EmployeeSalaryComponents.Add(new EmployeeSalaryComponent
        {
            EmployeeId = employee.Id,
            SalaryComponentId = basic.Id,
            EffectiveFrom = new DateOnly(2024, 1, 1),
            Amount = 10000m,
            IsActiveComponent = true,
        });

        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Status = PayrollStatus.Calculated,
            GrossSalary = 7777m,
            TotalAllowances = 0m,
            TotalDeductions = 0m,
            NetSalary = 7777m,
            BankName = "Test Bank",
            BankAccountNumber = $"ACC-{tag}",
        };

        for (var i = 0; i < 2; i++)
        {
            payroll.PayrollItems.Add(new PayrollItem
            {
                ItemName = $"Seeded Item {i + 1}",
                Amount = 100m,
                Type = SalaryComponentType.Deduction,
                Source = PayrollItemSource.SalaryComponent,
            });
        }

        context.Payrolls.Add(payroll);
        await context.SaveChangesAsync();

        return new GenerateSeed(
            period.Id,
            payroll.Id,
            employee.Id,
            employee.UserId,
            payroll.PayrollItems.Select(x => x.Id).ToList());
    }

    private sealed record ZeroRecordSeed(
        int PeriodId,
        int EmployeeId,
        string AuditUserId,
        string AuditUserName);

    // A period with NO payroll records (so the authoritative
    // mode is Generate until a competitor says otherwise), a
    // fully valid employee input set, and a dedicated audit
    // actor. Deliberately does NOT seed a PayrollPolicy: see
    // PeriodRowLockHeldExternally_BlocksGenerate_UntilReleased.
    private static async Task<ZeroRecordSeed>
        SeedZeroRecordGenerateDataAsync(
            ApplicationDbContext context,
            string tag,
            int year,
            int month)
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

        var employee = await SeedHelper.CreateEmployeeAsync(
            context,
            department,
            null,
            tag);

        var basic = await EnsureSalaryComponentAsync(
            context,
            SalaryComponentCodes.Basic,
            "Basic Salary",
            SalaryComponentType.Basic);

        await EnsureSalaryComponentAsync(
            context,
            SalaryComponentCodes.Overtime,
            "Overtime",
            SalaryComponentType.Allowance);

        context.EmployeeBankAccounts.Add(new EmployeeBankAccount
        {
            EmployeeId = employee.Id,
            BankName = "Test Bank",
            AccountNumber = $"ACC-{tag}",
            IsPrimary = true,
            IsActive = true,
        });

        context.EmployeeSalaryComponents.Add(
            new EmployeeSalaryComponent
            {
                EmployeeId = employee.Id,
                SalaryComponentId = basic.Id,
                EffectiveFrom = new DateOnly(2024, 1, 1),
                Amount = 10000m,
                IsActiveComponent = true,
            });

        await context.SaveChangesAsync();

        // The employee's own user account: every audit row
        // written by the service must satisfy the AuditLog ->
        // ApplicationUser foreign key.
        var auditUser = await context.Users
            .AsNoTracking()
            .SingleAsync(x => x.Id == employee.UserId);

        return new ZeroRecordSeed(
            period.Id,
            employee.Id,
            auditUser.Id,
            auditUser.UserName!);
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
