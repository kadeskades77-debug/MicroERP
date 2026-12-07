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
// P2 Stage 2 - Draft Recovery on a REAL SQL Server (LocalDB).
//
// InMemory cannot prove this: its ignored transactions never roll
// anything back.
//
// DraftRecoverySuccessAuditFailure_... proves that the status flip
// (Draft -> Calculated) and its success audit share ONE
// transaction. Forcing the audit INSERT to fail (AuditLog ->
// ApplicationUser foreign key) while the transaction is still open
// rolls the whole operation back: the rows stay Draft and NO audit
// row escapes. The caller receives the controlled failure envelope
// instead of an exception.
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollDraftRecoveryRollbackTests
    : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    public PayrollDraftRecoveryRollbackTests(
        TestEnvironment environment)
    {
        _environment = environment;
    }

    [Fact]
    public async Task SuccessAuditFailure_RollsBackStatusFlips_AndWritesNoAuditRow()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedDraftDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 4);

        await using var actor = _environment.CreateActor();

        // The audit actor does NOT exist in Users, so the success
        // audit INSERT fails on the AuditLog -> ApplicationUser
        // foreign key while the recovery transaction is still open,
        // right before the commit.
        var audit = new AuditService(
            actor.Context,
            new HttpContextAccessor(),
            new FixedCurrentUser(
                "p2-recovery-missing-actor",
                "p2-recovery-missing-actor"));

        var service = CreateService(actor.Context, audit);

        var result = await service.RecoverDraftsAsync(
            seed.PeriodId,
            CancellationToken.None);

        // Controlled failure - never a raw exception.
        Assert.False(result.Success);
        Assert.Contains("rolled back", result.Message);
        Assert.Contains(
            "No payroll records were changed",
            result.Message);

        await using var verify = _environment.CreateActor();

        // Rollback proof: the status flip never committed - both
        // rows are exactly as they were seeded.
        var payrolls = await verify.Context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .Where(x => x.PayrollPeriodId == seed.PeriodId)
            .ToListAsync();

        Assert.Equal(2, payrolls.Count);
        Assert.All(
            payrolls,
            x => Assert.Equal(PayrollStatus.Draft, x.Status));
        Assert.All(
            payrolls,
            x => Assert.Equal(9000m, x.NetSalary));

        Assert.Equal(
            seed.ItemIds.OrderBy(x => x),
            payrolls
                .SelectMany(x => x.PayrollItems)
                .Select(x => x.Id)
                .OrderBy(x => x));

        // No audit row escaped: the write was part of the very
        // transaction that was rolled back.
        var periodKey = seed.PeriodId.ToString();

        Assert.Equal(
            0,
            await verify.Context.AuditLogs
                .AsNoTracking()
                .CountAsync(x =>
                    x.Action == "Recover Payroll Drafts" &&
                    x.EntityId == periodKey));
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

    private sealed record DraftSeed(
        int PeriodId,
        List<int> ItemIds);

    private static async Task<DraftSeed> SeedDraftDataAsync(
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

        var itemIds = new List<int>();

        // Two Draft payroll rows (one per employee), each with two
        // items - the rollback proof covers both rows.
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
                Status = PayrollStatus.Draft,
                GrossSalary = 9000m,
                TotalAllowances = 0m,
                TotalDeductions = 0m,
                NetSalary = 9000m,
                BankName = "Test Bank",
                BankAccountNumber = $"ACC-{tag}-{n}",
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

            itemIds.AddRange(
                payroll.PayrollItems.Select(x => x.Id));
        }

        return new DraftSeed(
            period.Id,
            itemIds);
    }

    // =========================================================
    // Fixed actor, pointing at a NONEXISTENT user account so the
    // audit insert fails inside the open transaction.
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
}
