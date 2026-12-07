using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.ConcurrencyTests;

// =========================================================
// P2 - Rejected-attempt audit on a REAL SQL Server (LocalDB).
//
// InMemory cannot prove any of this: its ignored transactions never
// roll anything back.
//
//  * RegenerateRejection_... proves the phase 2 rejection flow: a
//    failure INSIDE the generation transaction rolls back the whole
//    payroll mutation (row + items restored exactly), while the
//    rejected-attempt audit row - written AFTER the rolled back
//    transaction was disposed - commits in its own transaction and
//    SURVIVES with Outcome=Rejected / Modified=false.
//
//  * GenerateSuccessAudit_... proves the success audit is written
//    INSIDE the generation transaction: forcing the audit insert to
//    fail (AuditLog -> ApplicationUser foreign key) aborts the whole
//    operation and rolls the payroll mutation back to the original
//    row, with no audit row escaping.
// =========================================================
[Collection("SqlServerTests")]
public sealed class PayrollRejectedAuditPersistenceTests
    : IClassFixture<TestEnvironment>
{
    private readonly TestEnvironment _environment;

    public PayrollRejectedAuditPersistenceTests(
        TestEnvironment environment)
    {
        _environment = environment;
    }

    // =========================================================
    // Rollback of the mutation + survival of the rejected audit
    // =========================================================

    [Fact]
    public async Task RegenerateRejection_RollsBackPayrollMutation_ButRejectedAuditRowSurvives()
    {
        await using var setup = _environment.CreateActor();

        // Default PayrollPolicy IS seeded here (unlike the P1 rollback
        // fact): the attendance calculator must succeed so the run
        // reaches the Net salary check inside the transaction. The
        // 20000 deduction against a 10000 basic salary guarantees
        // "Net salary cannot be negative" AFTER ResetPayrollAsync has
        // already flushed the DELETE.
        var seed = await SeedGenerationDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2026,
            month: 12,
            withNegativeDeduction: true);

        await using var actor = _environment.CreateActor();

        var audit = new AuditService(
            actor.Context,
            new HttpContextAccessor(),
            new FixedCurrentUser(
                seed.AuditUserId,
                seed.AuditUserName));

        var service = CreateService(actor.Context, audit);

        var result = await service.GeneratePayrollAsync(
            seed.PeriodId,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Net salary cannot be negative", result.Message);

        var periodKey = seed.PeriodId.ToString();

        await using var verify = _environment.CreateActor();

        // ---------------------------------------------------------
        // Rollback proof: the seeded row and its items are exactly as
        // they were - the in-transaction DELETE was undone.
        // ---------------------------------------------------------
        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Calculated, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);

        Assert.Equal(
            seed.ItemIds.OrderBy(x => x),
            payroll.PayrollItems
                .Select(x => x.Id)
                .OrderBy(x => x));

        Assert.Equal(
            1,
            await verify.Context.Payrolls
                .CountAsync(x => x.PayrollPeriodId == seed.PeriodId));

        Assert.Equal(
            2,
            await verify.Context.PayrollItems
                .CountAsync(x => x.PayrollId == seed.PayrollId));

        // ---------------------------------------------------------
        // The rejected-attempt audit survived the rollback.
        // ---------------------------------------------------------
        var auditRow = await verify.Context.AuditLogs
            .AsNoTracking()
            .SingleAsync(x =>
                x.EntityName == "PayrollPeriod" &&
                x.EntityId == periodKey);

        Assert.Equal(
            PayrollGenerationReasons.RegenerateRejectedAction,
            auditRow.Action);
        Assert.Equal(seed.AuditUserId, auditRow.UserId);
        Assert.Equal(seed.AuditUserName, auditRow.UserName);

        Assert.NotNull(auditRow.NewValues);

        using var document = JsonDocument.Parse(auditRow.NewValues!);
        var payload = document.RootElement;

        Assert.Equal(
            "Regenerate",
            payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Contains(
            "Net salary cannot be negative",
            payload.GetProperty("Reason").GetString());
        Assert.Equal(
            "12/2026",
            payload.GetProperty("Period").GetString());
    }

    // =========================================================
    // Success audit participates in the generation transaction
    // =========================================================

    [Fact]
    public async Task GenerateSuccessAudit_WritesInsideGenerationTransaction_AndRollsBackWithIt()
    {
        await using var setup = _environment.CreateActor();

        var seed = await SeedGenerationDataAsync(
            setup.Context,
            SeedHelper.NextTag(),
            year: 2027,
            month: 1,
            withNegativeDeduction: false);

        await using var actor = _environment.CreateActor();

        // The audit actor does NOT exist in Users, so the success
        // audit INSERT fails on the AuditLog -> ApplicationUser
        // foreign key - while the generation transaction is still
        // open, right before the commit.
        var audit = new AuditService(
            actor.Context,
            new HttpContextAccessor(),
            new FixedCurrentUser(
                "p2-missing-audit-actor",
                "p2-missing-audit-actor"));

        var service = CreateService(actor.Context, audit);

        await Assert.ThrowsAnyAsync<DbUpdateException>(
            () => service.GeneratePayrollAsync(
                seed.PeriodId,
                CancellationToken.None));

        var periodKey = seed.PeriodId.ToString();

        await using var verify = _environment.CreateActor();

        // Rollback proof: the reset / rebuild never committed.
        var payroll = await verify.Context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .SingleAsync(x => x.Id == seed.PayrollId);

        Assert.Equal(PayrollStatus.Calculated, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);

        Assert.Equal(
            seed.ItemIds.OrderBy(x => x),
            payroll.PayrollItems
                .Select(x => x.Id)
                .OrderBy(x => x));

        Assert.Equal(
            1,
            await verify.Context.Payrolls
                .CountAsync(x => x.PayrollPeriodId == seed.PeriodId));

        // No audit row escaped: the write was part of the very
        // transaction that was rolled back.
        Assert.Equal(
            0,
            await verify.Context.AuditLogs
                .CountAsync(x => x.EntityId == periodKey));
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

    // IX_SalaryComponents_Code is unique and the class fixture
    // database is shared by every fact in this class.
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

    private sealed record GenerationSeed(
        int PeriodId,
        int PayrollId,
        int EmployeeId,
        string AuditUserId,
        string AuditUserName,
        List<int> ItemIds);

    private static async Task<GenerationSeed> SeedGenerationDataAsync(
        ApplicationDbContext context,
        string tag,
        int year,
        int month,
        bool withNegativeDeduction)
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

        // IX_PayrollPolicies_IsDefault is unique: both facts share the
        // class fixture database, so only the first fact seeds the
        // default policy; later facts reuse it.
        var hasDefaultPolicy = await context.PayrollPolicys
            .AsNoTracking()
            .AnyAsync(x => x.IsDefault);

        if (!hasDefaultPolicy)
        {
            context.PayrollPolicys.Add(new PayrollPolicy
            {
                Name = $"P2 Generate {tag}",
                IsDefault = true,
                WorkingDays = 22,
                WorkingMinutesPerDay = 480,
                MonthlyFreeMinutes = 0,
            });
            await context.SaveChangesAsync();
        }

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

        if (withNegativeDeduction)
        {
            var deduction = await EnsureSalaryComponentAsync(
                context,
                $"P2D{tag}",
                "P2 Tax",
                SalaryComponentType.Deduction);

            context.EmployeeSalaryComponents.Add(
                new EmployeeSalaryComponent
                {
                    EmployeeId = employee.Id,
                    SalaryComponentId = deduction.Id,
                    EffectiveFrom = new DateOnly(2024, 1, 1),
                    Amount = 20000m,
                    IsActiveComponent = true,
                });
        }

        await context.SaveChangesAsync();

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

        // The employee's own user account: the audit row must satisfy
        // the AuditLog -> ApplicationUser foreign key.
        var auditUser = await context.Users
            .AsNoTracking()
            .SingleAsync(x => x.Id == employee.UserId);

        return new GenerationSeed(
            period.Id,
            payroll.Id,
            employee.Id,
            auditUser.Id,
            auditUser.UserName!,
            payroll.PayrollItems.Select(x => x.Id).ToList());
    }

    // =========================================================
    // Fixed actor, pointing at a pre-seeded user account.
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
