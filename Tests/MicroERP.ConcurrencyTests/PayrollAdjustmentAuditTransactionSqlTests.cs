using AutoMapper;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Application.Features.Payrolls.Adjustments.Services;
using MicroERP.Application.Features.Payrolls.Adjustments.Validators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domain.Audit;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.ConcurrencyTests;

// =========================================================
// PayrollAdjustment audit transaction integrity on a REAL SQL
// Server (LocalDB).
//
// InMemory cannot prove any of this: its ignored transactions
// never roll anything back.
//
// All five mutating operations of PayrollAdjustmentService must
// persist the financial row and its AuditLog row in ONE shared
// transaction on the scoped ApplicationDbContext:
//
//   BeginTransaction -> Save Adjustment -> Save Audit -> Commit
//
// For every operation this class proves BOTH sides:
//
//  * SUCCESS: the adjustment row AND the audit row commit.
//  * AUDIT FAILURE: the audit INSERT is the operation that fails
//    (AuditLog -> ApplicationUser foreign key, SqlException 547)
//    AFTER the financial SaveChanges already succeeded inside the
//    open transaction - proven by a probe that reads the financial
//    state from the very same context/transaction just before the
//    real AuditService writes. The whole unit then rolls back:
//    no financial row, no audit row.
//
// The batch case additionally proves that a failure never leaves
// PARTIAL financial rows behind (all N rows or none).
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollAdjustmentAuditTransactionSqlTests
    : IClassFixture<TestEnvironment>
{
    private const int ForeignKeyViolationNumber = 547;

    private const string MissingAuditActorId =
        "pa-tx-missing-audit-actor";

    private readonly TestEnvironment _environment;

    public PayrollAdjustmentAuditTransactionSqlTests(
        TestEnvironment environment)
    {
        _environment = environment;
    }


    // =========================================================
    // 1. Ordinary Create
    // =========================================================

    [Fact]
    public async Task Create_Success_CommitsAdjustmentAndAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedBasicAsync(
            setup.Context, tag, year: 2028, month: 1);

        await using var actor = _environment.CreateActor();
        var service = CreateService(
            actor.Context,
            CreateRealAudit(
                actor.Context, seed.AuditUserId, seed.AuditUserName));

        var result = await service.CreateAsync(
            MakeCreateDto(seed.EmployeeId, seed.PeriodId, tag),
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        await using var verify = _environment.CreateActor();

        var adjustment = await verify.Context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync(x => x.EmployeeId == seed.EmployeeId);

        Assert.Equal(250m, adjustment.Amount);
        Assert.False(adjustment.IsApplied);

        var audit = await SingleAuditAsync(verify.Context, tag);

        Assert.Equal("Create", audit.Action);
        Assert.Equal(adjustment.Id.ToString(), audit.EntityId);
        Assert.Equal(seed.AuditUserId, audit.UserId);
        Assert.Contains(
            $"SQL Create {tag}",
            audit.NewValues ?? string.Empty);
    }


    [Fact]
    public async Task Create_AuditFailure_RollsBackAdjustmentAndLeavesNoAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedBasicAsync(
            setup.Context, tag, year: 2028, month: 2);

        await using var actor = _environment.CreateActor();

        var baseline = await actor.Context.PayrollAdjustments
            .AsNoTracking()
            .CountAsync();

        var audit = new ProbingAuditService(
            actor.Context,
            CreateMissingActorAudit(actor.Context),
            async context =>
            {
                // The financial row is ALREADY inside the open
                // transaction when the audit runs.
                Assert.Equal(
                    baseline + 1,
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .CountAsync());
            });

        var service = CreateService(actor.Context, audit);

        await AssertAuditFailureAsync(
            () => service.CreateAsync(
                MakeCreateDto(seed.EmployeeId, seed.PeriodId, tag),
                CancellationToken.None));

        Assert.True(audit.TransactionWasOpen);
        Assert.True(audit.FinancialStateAsserted);

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            baseline,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync());

        Assert.Equal(
            0,
            await AuditCountAsync(verify.Context, tag));
    }


    // =========================================================
    // 2. EmployeeOvertime-linked Create
    // =========================================================

    [Fact]
    public async Task CreateFromOvertime_Success_CommitsAdjustmentAndAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedOvertimeAsync(
            setup.Context,
            tag,
            originalYear: 2028, originalMonth: 3,
            targetYear: 2028, targetMonth: 4);

        await using var actor = _environment.CreateActor();
        var service = CreateService(
            actor.Context,
            CreateRealAudit(
                actor.Context, seed.AuditUserId, seed.AuditUserName));

        var result = await service.CreateAsync(
            MakeOvertimeCreateDto(seed),
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        await using var verify = _environment.CreateActor();

        var adjustment = await verify.Context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync(x =>
                x.SourceOvertimeId == seed.OvertimeId);

        Assert.Equal(seed.EmployeeId, adjustment.EmployeeId);
        Assert.Equal(seed.Amount, adjustment.Amount);
        Assert.Equal(seed.TargetPeriodId, adjustment.PayrollPeriodId);

        var audit = await SingleAuditAsync(verify.Context, tag);

        Assert.Equal("Create", audit.Action);
        Assert.Equal(adjustment.Id.ToString(), audit.EntityId);
        Assert.Contains(
            seed.OvertimeId.ToString(),
            audit.NewValues ?? string.Empty);
    }


    [Fact]
    public async Task CreateFromOvertime_AuditFailure_RollsBackAdjustmentAndLeavesNoAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedOvertimeAsync(
            setup.Context,
            tag,
            originalYear: 2028, originalMonth: 5,
            targetYear: 2028, targetMonth: 6);

        await using var actor = _environment.CreateActor();

        var baseline = await actor.Context.PayrollAdjustments
            .AsNoTracking()
            .CountAsync();

        var audit = new ProbingAuditService(
            actor.Context,
            CreateMissingActorAudit(actor.Context),
            async context =>
            {
                Assert.Equal(
                    baseline + 1,
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .CountAsync());

                Assert.Equal(
                    1,
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .CountAsync(x =>
                            x.SourceOvertimeId ==
                            seed.OvertimeId));
            });

        var service = CreateService(actor.Context, audit);

        await AssertAuditFailureAsync(
            () => service.CreateAsync(
                MakeOvertimeCreateDto(seed),
                CancellationToken.None));

        Assert.True(audit.TransactionWasOpen);
        Assert.True(audit.FinancialStateAsserted);

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            0,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync(x =>
                    x.SourceOvertimeId == seed.OvertimeId));

        Assert.Equal(
            baseline,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync());

        Assert.Equal(
            0,
            await AuditCountAsync(verify.Context, tag));
    }


    // =========================================================
    // 3. Batch Create
    // =========================================================

    [Fact]
    public async Task CreateBatch_Success_CommitsAllRowsAndAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedBatchAsync(
            setup.Context, tag, year: 2028, month: 7);

        await using var actor = _environment.CreateActor();
        var service = CreateService(
            actor.Context,
            CreateRealAudit(
                actor.Context, seed.AuditUserId, seed.AuditUserName));

        var result = await service.CreateBatchAsync(
            MakeBatchDto(seed.PeriodId, seed.EmployeeIds, tag));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.CreatedCount);
        Assert.Equal(0, result.Data.SkippedDuplicateCount);

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            2,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync(x =>
                    x.PayrollPeriodId == seed.PeriodId));

        var audit = await SingleAuditAsync(verify.Context, tag);

        Assert.Equal("Create", audit.Action);
        Assert.Null(audit.EntityId);
        Assert.Contains(
            "\"Batch\":true",
            audit.NewValues ?? string.Empty);
        Assert.Contains(
            "\"CreatedCount\":2",
            audit.NewValues ?? string.Empty);
    }


    [Fact]
    public async Task CreateBatch_AuditFailure_LeavesNoPartialFinancialOrAuditRows()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedBatchAsync(
            setup.Context, tag, year: 2028, month: 8);

        await using var actor = _environment.CreateActor();

        var baseline = await actor.Context.PayrollAdjustments
            .AsNoTracking()
            .CountAsync();

        var audit = new ProbingAuditService(
            actor.Context,
            CreateMissingActorAudit(actor.Context),
            async context =>
            {
                // BOTH batch rows are already inside the open
                // transaction when the audit runs.
                Assert.Equal(
                    baseline + 2,
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .CountAsync());

                Assert.Equal(
                    2,
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .CountAsync(x =>
                            x.PayrollPeriodId == seed.PeriodId));
            });

        var service = CreateService(actor.Context, audit);

        await AssertAuditFailureAsync(
            () => service.CreateBatchAsync(
                MakeBatchDto(seed.PeriodId, seed.EmployeeIds, tag)));

        Assert.True(audit.TransactionWasOpen);
        Assert.True(audit.FinancialStateAsserted);

        await using var verify = _environment.CreateActor();

        // No partial financial rows survive.
        Assert.Equal(
            0,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync(x =>
                    x.PayrollPeriodId == seed.PeriodId));

        Assert.Equal(
            baseline,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync());

        // And no audit row either.
        Assert.Equal(
            0,
            await AuditCountAsync(verify.Context, tag));
    }


    // =========================================================
    // 4. Update
    // =========================================================

    [Fact]
    public async Task Update_Success_CommitsChangedRowAndAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedAdjustmentAsync(
            setup.Context, tag, year: 2028, month: 9);

        await using var actor = _environment.CreateActor();
        var service = CreateService(
            actor.Context,
            CreateRealAudit(
                actor.Context, seed.AuditUserId, seed.AuditUserName));

        var newTitle = $"Updated {tag}";

        var result = await service.UpdateAsync(
            seed.AdjustmentId,
            new UpdatePayrollAdjustmentDto
            {
                Title = newTitle,
                Amount = 999m,
            },
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        await using var verify = _environment.CreateActor();

        var adjustment = await verify.Context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.AdjustmentId);

        Assert.Equal(newTitle, adjustment.Title);
        Assert.Equal(999m, adjustment.Amount);

        var audit = await SingleAuditAsync(verify.Context, tag);

        Assert.Equal("Update", audit.Action);
        Assert.Equal(seed.AdjustmentId.ToString(), audit.EntityId);
        Assert.NotNull(audit.OldValues);
        Assert.NotNull(audit.NewValues);
        Assert.Contains(newTitle, audit.NewValues);
        Assert.Contains(seed.OriginalTitle, audit.OldValues);
    }


    [Fact]
    public async Task Update_AuditFailure_RollsBackChangedRowAndLeavesNoAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedAdjustmentAsync(
            setup.Context, tag, year: 2028, month: 10);

        await using var actor = _environment.CreateActor();

        var newTitle = $"RolledBack {tag}";

        var audit = new ProbingAuditService(
            actor.Context,
            CreateMissingActorAudit(actor.Context),
            async context =>
            {
                // The UPDATE already happened inside the open
                // transaction when the audit runs.
                var stored = await context.PayrollAdjustments
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == seed.AdjustmentId);

                Assert.Equal(newTitle, stored.Title);
                Assert.Equal(999m, stored.Amount);
            });

        var service = CreateService(actor.Context, audit);

        await AssertAuditFailureAsync(
            () => service.UpdateAsync(
                seed.AdjustmentId,
                new UpdatePayrollAdjustmentDto
                {
                    Title = newTitle,
                    Amount = 999m,
                },
                CancellationToken.None));

        Assert.True(audit.TransactionWasOpen);
        Assert.True(audit.FinancialStateAsserted);

        await using var verify = _environment.CreateActor();

        var restored = await verify.Context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.AdjustmentId);

        Assert.Equal(seed.OriginalTitle, restored.Title);
        Assert.Equal(seed.OriginalAmount, restored.Amount);

        Assert.Equal(
            0,
            await AuditCountAsync(verify.Context, tag));
    }


    // =========================================================
    // 5. Delete
    // =========================================================

    [Fact]
    public async Task Delete_Success_RemovesRowAndCommitsAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedAdjustmentAsync(
            setup.Context, tag, year: 2028, month: 11);

        await using var actor = _environment.CreateActor();
        var service = CreateService(
            actor.Context,
            CreateRealAudit(
                actor.Context, seed.AuditUserId, seed.AuditUserName));

        var result = await service.DeleteAsync(seed.AdjustmentId);

        Assert.True(result.Success, result.Message);

        await using var verify = _environment.CreateActor();

        Assert.False(
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .AnyAsync(x => x.Id == seed.AdjustmentId));

        var audit = await SingleAuditAsync(verify.Context, tag);

        Assert.Equal("Delete", audit.Action);
        Assert.Equal(seed.AdjustmentId.ToString(), audit.EntityId);
        Assert.Contains(seed.OriginalTitle, audit.OldValues ?? string.Empty);
        Assert.Null(audit.NewValues);
    }


    [Fact]
    public async Task Delete_AuditFailure_RollsBackRemovalAndLeavesNoAudit()
    {
        var tag = SeedHelper.NextTag();

        await using var setup = _environment.CreateActor();
        var seed = await SeedAdjustmentAsync(
            setup.Context, tag, year: 2028, month: 12);

        await using var actor = _environment.CreateActor();

        var audit = new ProbingAuditService(
            actor.Context,
            CreateMissingActorAudit(actor.Context),
            async context =>
            {
                // The DELETE already happened inside the open
                // transaction when the audit runs.
                Assert.False(
                    await context.PayrollAdjustments
                        .AsNoTracking()
                        .AnyAsync(x =>
                            x.Id == seed.AdjustmentId));
            });

        var service = CreateService(actor.Context, audit);

        await AssertAuditFailureAsync(
            () => service.DeleteAsync(seed.AdjustmentId));

        Assert.True(audit.TransactionWasOpen);
        Assert.True(audit.FinancialStateAsserted);

        await using var verify = _environment.CreateActor();

        // The row is back: the delete was rolled back.
        Assert.True(
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .AnyAsync(x => x.Id == seed.AdjustmentId));

        Assert.Equal(
            0,
            await AuditCountAsync(verify.Context, tag));
    }


    // =========================================================
    // Service factory
    // =========================================================

    private static PayrollAdjustmentService CreateService(
        ApplicationDbContext context,
        IAuditService audit) =>
        new(
            context,
            CreateMapper(),
            audit,
            new CreatePayrollAdjustmentForAllEmployeesValidator());

    private static IMapper CreateMapper() =>
        new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollAdjustmentProfile>())
            .CreateMapper();


    // =========================================================
    // Audit doubles
    // =========================================================

    private static AuditService CreateRealAudit(
        ApplicationDbContext context,
        string userId,
        string userName) =>
        new(
            context,
            new HttpContextAccessor(),
            new FixedCurrentUser(userId, userName));

    // The actor does not exist in AspNetUsers, so the AuditLog ->
    // ApplicationUser foreign key makes the audit INSERT fail - and
    // it can only be reached AFTER the financial SaveChanges has
    // already returned successfully.
    private static AuditService CreateMissingActorAudit(
        ApplicationDbContext context) =>
        CreateRealAudit(
            context, MissingAuditActorId, MissingAuditActorId);

    private static async Task AssertAuditFailureAsync(
        Func<Task> operation)
    {
        var thrown = await Record.ExceptionAsync(operation);

        var updateException =
            Assert.IsType<DbUpdateException>(thrown);

        var sqlException = FindSqlException(updateException);

        Assert.NotNull(sqlException);
        Assert.Equal(
            ForeignKeyViolationNumber,
            sqlException!.Number);
    }

    private static SqlException? FindSqlException(
        Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException)
                return sqlException;
        }

        return null;
    }


    // =========================================================
    // Seeding
    // =========================================================

    private sealed record BasicSeed(
        int EmployeeId,
        string AuditUserId,
        string AuditUserName,
        int PeriodId);

    private static async Task<BasicSeed> SeedBasicAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month)
    {
        var department =
            await SeedHelper.CreateDepartmentAsync(context, tag);

        var employee =
            await SeedHelper.CreateEmployeeAsync(
                context, department, null, tag);

        var period =
            await AddPeriodAsync(context, year, month);

        return new BasicSeed(
            employee.Id,
            employee.UserId,
            $"u-{tag}",
            period.Id);
    }

    private sealed record AdjustmentSeed(
        int AdjustmentId,
        int EmployeeId,
        int PeriodId,
        string AuditUserId,
        string AuditUserName,
        string OriginalTitle,
        decimal OriginalAmount);

    private static async Task<AdjustmentSeed> SeedAdjustmentAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month)
    {
        var basic =
            await SeedBasicAsync(context, tag, year, month);

        var title = $"Seeded {tag}";

        var adjustment = new PayrollAdjustment
        {
            EmployeeId = basic.EmployeeId,
            PayrollPeriodId = basic.PeriodId,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = title,
            Notes = tag,
            Amount = 150m,
            IsApplied = false,
        };

        context.PayrollAdjustments.Add(adjustment);
        await context.SaveChangesAsync();

        return new AdjustmentSeed(
            adjustment.Id,
            basic.EmployeeId,
            basic.PeriodId,
            basic.AuditUserId,
            basic.AuditUserName,
            title,
            150m);
    }

    private sealed record BatchSeed(
        int PeriodId,
        IReadOnlyList<int> EmployeeIds,
        string AuditUserId,
        string AuditUserName);

    private static async Task<BatchSeed> SeedBatchAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month)
    {
        var first =
            await SeedBasicAsync(context, $"{tag}a", year, month);

        var secondDepartment =
            await SeedHelper.CreateDepartmentAsync(context, $"{tag}b");

        var secondEmployee =
            await SeedHelper.CreateEmployeeAsync(
                context, secondDepartment, null, $"{tag}b");

        return new BatchSeed(
            first.PeriodId,
            new[] { first.EmployeeId, secondEmployee.Id },
            first.AuditUserId,
            first.AuditUserName);
    }

    private sealed record OvertimeSeed(
        int EmployeeId,
        int OriginalPeriodId,
        int TargetPeriodId,
        int OvertimeId,
        string AuditUserId,
        string AuditUserName,
        string Tag,
        string Title,
        decimal Amount);

    private static async Task<OvertimeSeed> SeedOvertimeAsync(
        ApplicationDbContext context,
        string tag,
        int originalYear,
        int originalMonth,
        int targetYear,
        int targetMonth)
    {
        var basic = await SeedBasicAsync(
            context, tag, originalYear, originalMonth);

        var targetPeriod = await AddPeriodAsync(
            context, targetYear, targetMonth);

        // The service derives SalaryComponentId from the stored
        // OVERTIME component, so it must exist first. IX on Code is
        // unique and the class fixture database is shared by every
        // fact in this class.
        await EnsureOvertimeComponentAsync(context);

        var overtime = new EmployeeOvertime
        {
            EmployeeId = basic.EmployeeId,
            StartDateTime =
                new DateTime(originalYear, originalMonth, 15, 22, 0, 0),
            EndDateTime =
                new DateTime(originalYear, originalMonth, 15, 23, 0, 0),
            TotalMinutes = 60,
            HourlyRate = 100m,
            Multiplier = 1.0m,
            Amount = 100m,
            Type = OvertimeType.Normal,
            Status = OvertimeStatus.Approved,
            Source = OvertimeSource.Manual,
            IsPaid = false,
            PayrollItemId = null,
        };

        context.EmployeeOvertimes.Add(overtime);

        // The original payroll for the overtime period must already
        // be Paid before a linked adjustment may be created.
        context.Payrolls.Add(new Payroll
        {
            EmployeeId = basic.EmployeeId,
            PayrollPeriodId = basic.PeriodId,
            Status = PayrollStatus.Paid,
            GrossSalary = 10000m,
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = 0m,
            NetSalary = 10000m,
            PaidOn = DateTime.UtcNow,
        });

        await context.SaveChangesAsync();

        return new OvertimeSeed(
            basic.EmployeeId,
            basic.PeriodId,
            targetPeriod.Id,
            overtime.Id,
            basic.AuditUserId,
            basic.AuditUserName,
            tag,
            $"Overtime - {overtime.StartDateTime:yyyy-MM-dd}",
            overtime.Amount);
    }

    private static async Task EnsureOvertimeComponentAsync(
        ApplicationDbContext context)
    {
        var code = SalaryComponentCodes.Overtime;

        var existing = await context.SalaryComponents
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Code == code);

        if (existing is not null)
            return;

        context.SalaryComponents.Add(new SalaryComponent
        {
            NameAr = "Overtime",
            NameEn = "Overtime",
            Code = code,
            Type = SalaryComponentType.Allowance,
            CalculationType = CalculationType.FixedAmount,
        });

        await context.SaveChangesAsync();
    }

    private static async Task<PayrollPeriod> AddPeriodAsync(
        ApplicationDbContext context,
        int year,
        int month,
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = status,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(
                year,
                month,
                DateTime.DaysInMonth(year, month)),
        };

        context.PayrollPeriods.Add(period);
        await context.SaveChangesAsync();

        return period;
    }


    // =========================================================
    // DTOs
    // =========================================================

    private static CreatePayrollAdjustmentDto MakeCreateDto(
        int employeeId,
        int periodId,
        string tag) =>
        new()
        {
            EmployeeId = employeeId,
            PayrollPeriodId = periodId,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = $"SQL Create {tag}",
            Notes = tag,
            Amount = 250m,
        };

    private static CreatePayrollAdjustmentDto MakeOvertimeCreateDto(
        OvertimeSeed seed) =>
        new()
        {
            EmployeeId = seed.EmployeeId,
            PayrollPeriodId = seed.TargetPeriodId,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = seed.Title,
            Notes = seed.Tag,
            Amount = seed.Amount,
            SourceOvertimeId = seed.OvertimeId,
        };

    private static CreatePayrollAdjustmentForAllEmployeesDto
        MakeBatchDto(
            int periodId,
            IReadOnlyList<int> employeeIds,
            string tag) =>
        new()
        {
            PayrollPeriodId = periodId,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = $"SQL Batch {tag}",
            Notes = tag,
            Amount = 75m,
            TargetingMode =
                PayrollAdjustmentTargetingMode.SelectedEmployees,
            EmployeeIds = employeeIds.ToList(),
        };


    // =========================================================
    // Verification helpers
    // =========================================================

    // Every fact embeds its unique tag in the audited payload, so
    // audit rows written by sibling facts in the shared class
    // fixture database never collide with these assertions.
    // Create/Update/Batch carry the tag in NewValues, Delete only
    // in OldValues (its NewValues is null by contract).
    private static Task<int> AuditCountAsync(
        ApplicationDbContext context,
        string tag) =>
        context.AuditLogs
            .AsNoTracking()
            .CountAsync(x =>
                x.EntityName == "PayrollAdjustment" &&
                ((x.NewValues != null &&
                  x.NewValues.Contains(tag)) ||
                 (x.OldValues != null &&
                  x.OldValues.Contains(tag))));

    private static async Task<AuditLog> SingleAuditAsync(
        ApplicationDbContext context,
        string tag)
    {
        var rows = await context.AuditLogs
            .AsNoTracking()
            .Where(x =>
                x.EntityName == "PayrollAdjustment" &&
                ((x.NewValues != null &&
                  x.NewValues.Contains(tag)) ||
                 (x.OldValues != null &&
                  x.OldValues.Contains(tag))))
            .ToListAsync();

        var row = Assert.Single(rows);

        return row;
    }


    // =========================================================
    // Fixed actor, pointing at a pre-seeded user account so the
    // AuditLog -> ApplicationUser foreign key is satisfied.
    // =========================================================

    private sealed class FixedCurrentUser : ICurrentUserService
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


    // =========================================================
    // Wraps the REAL AuditService and, immediately before it
    // writes, captures the financial state from the very same
    // context/transaction - proving the financial SaveChanges
    // already succeeded when the audit fails.
    // =========================================================

    private sealed class ProbingAuditService : IAuditService
    {
        private readonly ApplicationDbContext _context;
        private readonly IAuditService _inner;
        private readonly Func<ApplicationDbContext, Task>
            _assertFinancialState;

        public ProbingAuditService(
            ApplicationDbContext context,
            IAuditService inner,
            Func<ApplicationDbContext, Task> assertFinancialState)
        {
            _context = context;
            _inner = inner;
            _assertFinancialState = assertFinancialState;
        }

        public bool TransactionWasOpen { get; private set; }

        public bool FinancialStateAsserted { get; private set; }

        public async Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            TransactionWasOpen =
                _context.Database.CurrentTransaction is not null;

            await _assertFinancialState(_context);

            FinancialStateAsserted = true;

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
            throw new NotSupportedException();

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(
            int id) =>
            throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
