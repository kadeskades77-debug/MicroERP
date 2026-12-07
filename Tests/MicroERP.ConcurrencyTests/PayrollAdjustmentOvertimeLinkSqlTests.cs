using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.ConcurrencyTests;

// =========================================================
// P3-B - Post-paid overtime linkage on a REAL SQL Server
// (LocalDB). InMemory cannot prove any of this: its ignored
// transactions never roll anything back and it has no real
// unique indexes.
//
//  * MarkAsPaid rollback: the audit runs BEFORE the commit, so a
//    failing audit must undo the payroll status change AND the
//    linked-overtime IsPaid flip together.
//
//  * MarkPeriodAsPaid rollback: forcing SaveChanges to fail inside
//    the payment transaction must undo the same mutations.
//
//  * Success path: the linked IsPaid flip actually commits.
//
//  * The filtered unique index on SourceOvertimeId (migration
//    20261201194857) exists in the schema: a second claim on the
//    same overtime is rejected with SqlException 2601/2627, while
//    multiple unlinked (NULL) adjustments remain allowed.
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollAdjustmentOvertimeLinkSqlTests
    : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    public PayrollAdjustmentOvertimeLinkSqlTests(
        TestEnvironment environment)
    {
        _environment = environment;
    }


    // =========================================================
    // 1. MarkAsPaidAsync - audit failure rolls back the whole
    //    payment, including the linked-overtime IsPaid flip
    // =========================================================

    [Fact]
    public async Task MarkAsPaid_AuditFailure_RollsBackLinkedOvertimePayment()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedLinkedPaymentAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2026,
            month: 11);

        await using var actor = _environment.CreateActor();

        var service = CreateService(
            actor.Context,
            new ThrowingAuditService());

        var thrown = await Record.ExceptionAsync(
            () => service.MarkAsPaidAsync(
                seed.PayrollId,
                seed.PayerUserId,
                CancellationToken.None));

        Assert.IsType<InvalidOperationException>(thrown);

        await using var verify = _environment.CreateActor();

        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Approved, payroll.Status);
        Assert.Null(payroll.PaidOn);

        var overtime = await verify.Context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.OvertimeId);

        Assert.False(overtime.IsPaid);
    }


    // =========================================================
    // 2. MarkPeriodAsPaidAsync - SaveChanges failure inside the
    //    transaction rolls the same mutations back
    // =========================================================

    [Fact]
    public async Task MarkPeriodAsPaid_SaveFailure_RollsBackLinkedOvertimePayment()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedLinkedPaymentAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2026,
            month: 12);

        await using var actor = _environment.CreateActor();

        // Poison a tracked row so the single SaveChanges inside the
        // payment transaction fails: Title is NOT NULL in SQL, so
        // setting it to null makes the UPDATE abort.
        var adjustment = await actor.Context.PayrollAdjustments
            .SingleAsync(x => x.SourceOvertimeId == seed.OvertimeId);

        adjustment.Title = null!;

        var service = CreateService(
            actor.Context,
            new NoOpAuditService());

        var thrown = await Record.ExceptionAsync(
            () => service.MarkPeriodAsPaidAsync(
                seed.PeriodId,
                seed.PayerUserId,
                CancellationToken.None));

        Assert.NotNull(thrown);

        await using var verify = _environment.CreateActor();

        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Approved, payroll.Status);
        Assert.Null(payroll.PaidOn);

        var overtime = await verify.Context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.OvertimeId);

        Assert.False(overtime.IsPaid);

        // The poison itself never committed either.
        var storedAdjustment = await verify.Context.PayrollAdjustments
            .AsNoTracking()
            .SingleAsync(x => x.SourceOvertimeId == seed.OvertimeId);

        Assert.False(string.IsNullOrEmpty(storedAdjustment.Title));
    }


    // =========================================================
    // 3. Success path - the linked IsPaid flip commits
    // =========================================================

    [Fact]
    public async Task MarkAsPaid_Success_CommitsLinkedOvertimePayment()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedLinkedPaymentAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 1);

        await using var actor = _environment.CreateActor();

        var service = CreateService(
            actor.Context,
            new NoOpAuditService());

        var result = await service.MarkAsPaidAsync(
            seed.PayrollId,
            seed.PayerUserId,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        await using var verify = _environment.CreateActor();

        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Paid, payroll.Status);
        Assert.NotNull(payroll.PaidOn);

        var overtime = await verify.Context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync(x => x.Id == seed.OvertimeId);

        Assert.True(overtime.IsPaid);
    }


    // =========================================================
    // 4. Filtered unique index - a second claim on the same
    //    overtime is rejected by the store
    // =========================================================

    [Fact]
    public async Task DuplicateClaim_OnRealSql_IsRejectedByUniqueIndex()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedLinkedPaymentAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 2);

        await using var writer = _environment.CreateActor();

        writer.Context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = seed.EmployeeId,
            PayrollPeriodId = seed.PeriodId,
            Type = AdjustmentType.Bonus,
            Title = "Second claim",
            Amount = 100m,
            IsApplied = false,
            SourceOvertimeId = seed.OvertimeId,
        });

        var thrown = await Record.ExceptionAsync(
            () => writer.Context.SaveChangesAsync());

        var updateException = Assert.IsType<DbUpdateException>(thrown);
        var sqlException = Assert.IsType<SqlException>(
            updateException.InnerException);

        Assert.Contains(
            sqlException.Number,
            new[] { 2601, 2627 });

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            1,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync(x => x.SourceOvertimeId == seed.OvertimeId));
    }


    // =========================================================
    // 5. The index is FILTERED - unlinked (NULL) adjustments are
    //    not constrained to one row
    // =========================================================

    [Fact]
    public async Task FilteredIndex_AllowsMultipleUnlinkedAdjustments()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedLinkedPaymentAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 3);

        await using var writer = _environment.CreateActor();

        for (var i = 0; i < 2; i++)
        {
            writer.Context.PayrollAdjustments.Add(new PayrollAdjustment
            {
                EmployeeId = seed.EmployeeId,
                PayrollPeriodId = seed.PeriodId,
                Type = AdjustmentType.Bonus,
                Title = $"Unlinked bonus {i + 1}",
                Amount = 50m,
                IsApplied = false,
                SourceOvertimeId = null,
            });
        }

        await writer.Context.SaveChangesAsync();

        await using var verify = _environment.CreateActor();

        Assert.Equal(
            2,
            await verify.Context.PayrollAdjustments
                .AsNoTracking()
                .CountAsync(x =>
                    x.EmployeeId == seed.EmployeeId &&
                    x.SourceOvertimeId == null));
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

    private sealed record LinkSeed(
        int PeriodId,
        int PayrollId,
        int EmployeeId,
        int OvertimeId,
        string PayerUserId);

    // One approved overtime claimed by an applied linked
    // adjustment, with the target payroll sitting in Approved state,
    // ready to be paid.
    private static async Task<LinkSeed> SeedLinkedPaymentAsync(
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

        // Payroll.PaidByUserId has a real FK to AspNetUsers, so the
        // payer must be an existing account.
        var payer = await SeedHelper.CreateUserAsync(context, tag);

        var employee = await SeedHelper.CreateEmployeeAsync(
            context,
            department,
            null,
            tag);

        var overtime = new EmployeeOvertime
        {
            EmployeeId = employee.Id,
            StartDateTime = new DateTime(year, month, 15, 22, 0, 0),
            EndDateTime = new DateTime(year, month, 15, 23, 0, 0),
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
        await context.SaveChangesAsync();

        context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Type = AdjustmentType.Bonus,
            Title = $"Overtime - {overtime.StartDateTime:yyyy-MM-dd}",
            Amount = overtime.Amount,
            IsApplied = true,
            SourceOvertimeId = overtime.Id,
        });

        context.Payrolls.Add(new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Status = PayrollStatus.Approved,
            GrossSalary = 10000m,
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = 0m,
            NetSalary = 10000m,
        });

        await context.SaveChangesAsync();

        var payroll = await context.Payrolls
            .AsNoTracking()
            .SingleAsync(x =>
                x.EmployeeId == employee.Id &&
                x.PayrollPeriodId == period.Id);

        return new LinkSeed(
            period.Id,
            payroll.Id,
            employee.Id,
            overtime.Id,
            payer.Id);
    }


    // =========================================================
    // Audit double - always fails, to prove the audit runs
    // before the commit in MarkAsPaidAsync.
    // =========================================================
    private sealed class ThrowingAuditService : IAuditService
    {
        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            Task.FromResult(Result<AuditLogDetailsDto>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(
                "Simulated audit failure before commit.");
    }
}
