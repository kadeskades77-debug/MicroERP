using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Validators;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroERP.LeavePolicyTests;

// =========================================================
// OD-16 — real SQL Server integration tests for the Leave Policy
// Balance Recalculation (Window 4 / Phase 3). Isolated database
// MicroERP_W4Recalc_Test (dropped/created by the fixture); the main
// application database is never used. Covers commit (OD-4/OD-6/
// OD-3/OD-8/OD-12), stale-preview rejection (OD-15), full rollback
// (OD-14), and the explicit-confirmation/no-op guards (OD-5).
// =========================================================

[Collection("W4RecalcSql")]
public sealed class LeavePolicyRecalculationSqlTests
    : IClassFixture<W4RecalcSqlFixture>, IAsyncLifetime
{
    private readonly W4RecalcSqlFixture _fixture;

    private IServiceScope _scope = null!;

    private ApplicationDbContext _context = null!;

    private LeavePolicyRecalculationService _service = null!;

    public LeavePolicyRecalculationSqlTests(W4RecalcSqlFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await ResetDataAsync();

        _scope = _fixture.CreateScope();

        _context = _scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        _service = CreateService(
            _scope.ServiceProvider.GetRequiredService<
                MicroERP.Application.Features.Audit.Interfaces.IAuditService>());
    }

    public async Task DisposeAsync()
    {
        _scope.Dispose();

        await Task.CompletedTask;
    }

    private LeavePolicyRecalculationService CreateService(
        MicroERP.Application.Features.Audit.Interfaces.IAuditService audit) =>
        new(
            _context,
            new RecalculationApplyDtoValidator(),
            audit,
            _fixture.CurrentUser,
            _scope.ServiceProvider
                .GetRequiredService<IServiceScopeFactory>());


    // =========================================================
    // Fixture helpers
    // =========================================================

    private async Task ResetDataAsync()
    {
        using var context = new ApplicationDbContext(
            _fixture.Options,
            _fixture.CurrentUser);

        var balances = await context.EmployeeLeaveBalances.ToListAsync();
        context.EmployeeLeaveBalances.RemoveRange(balances);

        var audits = await context.AuditLogs.ToListAsync();
        context.AuditLogs.RemoveRange(audits);

        var policies = await context.LeavePolicies.ToListAsync();
        context.LeavePolicies.RemoveRange(policies);

        var employees = await context.Employees.ToListAsync();
        context.Employees.RemoveRange(employees);

        await context.SaveChangesAsync();
    }

    private async Task<LeavePolicy> CreatePolicyAsync(
        LeaveType leaveType,
        decimal daysPerMonth,
        int maximumDaysPerYear,
        bool requiresBalance = true,
        bool isActive = true)
    {
        var policy = new LeavePolicy
        {
            LeaveType = leaveType,
            DaysPerMonth = daysPerMonth,
            MaximumDaysPerYear = maximumDaysPerYear,
            RequiresBalance = requiresBalance
        };

        _context.LeavePolicies.Add(policy);
        await _context.SaveChangesAsync();

        // ApplyAuditRules forces IsActive = true on insert; apply an
        // intended inactive flag after the row exists (same pattern
        // as LeaveBalanceGeneratorTests).
        if (!isActive)
        {
            policy.IsActive = false;
            await _context.SaveChangesAsync();
        }

        DetachAll();

        return policy;
    }

    // The service must read every token input from the database, not
    // from the change tracker: EF materializes numeric(5,2) as a
    // decimal with scale 2 ("2.00") while an in-memory 2m keeps scale
    // 0 ("2"), which would change the SHA-256 preview token. In
    // production Preview and Apply run in separate request scopes, so
    // detaching the test context after seeding reproduces that.
    private void DetachAll()
    {
        foreach (var entry in _context.ChangeTracker.Entries())
        {
            entry.State = EntityState.Detached;
        }
    }

    private async Task<Employee> CreateEmployeeAsync(DateTime hireDate)
    {
        var tag = Guid.NewGuid().ToString("N")[..10];

        var department = new Department
        {
            Code = "D" + tag,
            NameAr = "Dept " + tag,
            NameEn = "Dept " + tag,
            HasManager = false
        };

        var user = new ApplicationUser
        {
            UserName = "u" + tag,
            FullName = "Employee " + tag,
            IsActive = true
        };

        var employee = new Employee
        {
            User = user,
            Department = department,
            Phone = "9" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999),
            Salary = 5000m,
            HireDate = hireDate,
            Status = EmployeeStatus.Active,
            IsActive = true
        };

        _context.Employees.Add(employee);
        await _context.SaveChangesAsync();

        DetachAll();

        return employee;
    }

    private async Task<EmployeeLeaveBalance> AddBalanceAsync(
        int employeeId,
        LeaveType leaveType,
        int year,
        int totalDays,
        int usedDays)
    {
        var balance = new EmployeeLeaveBalance
        {
            EmployeeId = employeeId,
            LeaveType = leaveType,
            Year = year,
            TotalDays = totalDays,
            UsedDays = usedDays
        };

        _context.EmployeeLeaveBalances.Add(balance);
        await _context.SaveChangesAsync();

        DetachAll();

        return balance;
    }

    private async Task<EmployeeLeaveBalance?> FreshBalanceAsync(
        int employeeId,
        LeaveType leaveType,
        int year) =>
        await _context.EmployeeLeaveBalances
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.EmployeeId == employeeId &&
                x.LeaveType == leaveType &&
                x.Year == year);

    private async Task<List<AuditLog>> RecalculationAuditsAsync() =>
        await _context.AuditLogs
            .AsNoTracking()
            .Where(x => x.Action == AuditActions.Recalculate)
            .OrderBy(x => x.Id)
            .ToListAsync();

    private static RecalculationApplyDto ApplyDto(string previewToken) =>
        new() { PreviewToken = previewToken, ConfirmApply = true };

    // OD-2: the approved existing month-based proration formula,
    // restated as the expected value for assertions.
    private static int ExpectedEntitlement(
        DateTime hireDate,
        LeaveType leaveType,
        decimal daysPerMonth,
        int maximumDaysPerYear,
        int year)
    {
        int totalDays;

        if (hireDate.Year < year)
        {
            totalDays = maximumDaysPerYear;
        }
        else
        {
            var remainingMonths = 12 - hireDate.Month + 1;

            totalDays = leaveType == LeaveType.Annual ||
                        leaveType == LeaveType.Sick
                ? (int)Math.Round(
                    remainingMonths * daysPerMonth,
                    MidpointRounding.AwayFromZero)
                : maximumDaysPerYear;
        }

        return Math.Min(totalDays, maximumDaysPerYear);
    }


    // =========================================================
    // Preview
    // =========================================================

    [Fact]
    public async Task Preview_ReturnsConfirmationWithImpactRows_AndMissingRowReportOnly()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var empA = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        var empB = await CreateEmployeeAsync(
            new DateTime(year, 6, 15));
        var empC = await CreateEmployeeAsync(new DateTime(2019, 1, 1));

        await AddBalanceAsync(empA.Id, LeaveType.Annual, year, 10, 5);
        await AddBalanceAsync(empB.Id, LeaveType.Annual, year, 99, 7);

        var preview = await _service.PreviewAsync(policy.Id);

        Assert.True(preview.Success);
        Assert.True(preview.RequiresConfirmation);

        var data = preview.Data!;

        Assert.True(data.IsRecalculationApplicable);
        Assert.Equal(year, data.Year);
        Assert.Equal("Annual", data.LeaveTypeName);
        Assert.True(data.HasChanges);
        Assert.False(string.IsNullOrWhiteSpace(data.PreviewToken));

        Assert.Equal(3, data.EmployeeCount);
        Assert.Equal(2, data.AffectedRowCount);
        Assert.Equal(1, data.MissingRowReportCount);
        Assert.Equal(2, data.ChangedRowCount);

        var rowA = data.Rows.Single(x => x.EmployeeId == empA.Id);
        Assert.Equal("Increase", rowA.ChangeType);
        Assert.Equal(24, rowA.NewEntitlement);
        Assert.Equal(24, rowA.NewTotalDays);   // max(24, 5)
        Assert.Equal(19, rowA.NewRemainingDays);
        Assert.Equal(5, rowA.UsedDays);

        var rowB = data.Rows.Single(x => x.EmployeeId == empB.Id);
        var expectedB = ExpectedEntitlement(
            new DateTime(year, 6, 15), LeaveType.Annual, 2m, 24, year);
        Assert.Equal("Decrease", rowB.ChangeType);
        Assert.Equal(expectedB, rowB.NewEntitlement);
        Assert.Equal(Math.Max(expectedB, 7), rowB.NewTotalDays);
        Assert.Equal(Math.Max(expectedB, 7) - 7, rowB.NewRemainingDays);
        Assert.Equal(7, rowB.UsedDays);

        var rowC = data.Rows.Single(x => x.EmployeeId == empC.Id);
        Assert.False(rowC.HasBalanceRow);
        Assert.Equal("MissingBalanceRow", rowC.ChangeType);
        Assert.Null(rowC.NewTotalDays);
        Assert.Null(rowC.UsedDays);

        // OD-8: Preview is read-only — no balance row was created for
        // the employee without one (generation stays Window 3).
        Assert.Null(await FreshBalanceAsync(
            empC.Id, LeaveType.Annual, year));

        // Preview must never write an audit event (audit is Apply-only).
        Assert.Empty(await RecalculationAuditsAsync());
    }

    [Fact]
    public async Task Preview_ProducesDeterministicToken_AcrossCalls()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Annual, year, 10, 5);

        var first = await _service.PreviewAsync(policy.Id);
        var second = await _service.PreviewAsync(policy.Id);

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.False(string.IsNullOrWhiteSpace(first.Data!.PreviewToken));
        Assert.Equal(first.Data.PreviewToken, second.Data!.PreviewToken);
    }

    [Fact]
    public async Task Preview_NonBalancePolicy_IsNotApplicable_AndWritesNothing()
    {
        var policy = await CreatePolicyAsync(
            LeaveType.Marriage, 0m, 3, requiresBalance: false);

        var preview = await _service.PreviewAsync(policy.Id);

        Assert.True(preview.Success);
        Assert.False(preview.RequiresConfirmation);

        var data = preview.Data!;
        Assert.False(data.IsRecalculationApplicable);
        Assert.Equal(string.Empty, data.PreviewToken);
        Assert.Contains("does not use balances", data.Message);
        Assert.Empty(data.Rows);

        Assert.Empty(await RecalculationAuditsAsync());
    }

    [Fact]
    public async Task Preview_InactivePolicy_IsNotApplicable()
    {
        var policy = await CreatePolicyAsync(
            LeaveType.Sick, 1.5m, 15, isActive: false);

        var preview = await _service.PreviewAsync(policy.Id);

        Assert.True(preview.Success);
        Assert.False(preview.RequiresConfirmation);

        var data = preview.Data!;
        Assert.False(data.IsRecalculationApplicable);
        Assert.Contains("inactive", data.Message);

        Assert.Empty(await RecalculationAuditsAsync());
    }


    // =========================================================
    // Apply — commit path (OD-4, OD-6, OD-3, OD-8, OD-12)
    // =========================================================

    [Fact]
    public async Task Apply_CommitsMappingA_PreservesUsedDays_LeavesOtherYearUntouched_MissingRowsNotCreated()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var empA = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        var empB = await CreateEmployeeAsync(
            new DateTime(year, 6, 15));
        var empC = await CreateEmployeeAsync(new DateTime(2019, 1, 1));

        await AddBalanceAsync(empA.Id, LeaveType.Annual, year, 10, 5);
        await AddBalanceAsync(empB.Id, LeaveType.Annual, year, 99, 7);
        await AddBalanceAsync(empA.Id, LeaveType.Annual, year - 1, 999, 3);

        var preview = await _service.PreviewAsync(policy.Id);
        Assert.True(preview.Success);

        var apply = await _service.ApplyAsync(
            policy.Id,
            ApplyDto(preview.Data!.PreviewToken));

        Assert.True(apply.Success);
        Assert.Equal("Success", apply.Data!.Result);
        Assert.Equal(2, apply.Data.ProcessedRowCount);
        Assert.Equal(2, apply.Data.ChangedRowCount);
        Assert.Equal(1, apply.Data.MissingRowReportCount);
        Assert.Equal(3, apply.Data.EmployeeCount);
        Assert.Equal(0, apply.Data.SkippedRowCount); // processed - changed
        Assert.Equal(policy.Id, apply.Data.PolicyId);
        Assert.Equal(year, apply.Data.Year);

        // OD-4 mapping A + OD-6 UsedDays preserved (fresh read, so a
        // committed transaction is proven, not the change tracker).
        var freshA = await FreshBalanceAsync(
            empA.Id, LeaveType.Annual, year);
        Assert.NotNull(freshA);
        Assert.Equal(24, freshA!.TotalDays);
        Assert.Equal(5, freshA.UsedDays);
        Assert.Equal(19, freshA.RemainingDays);

        var freshB = await FreshBalanceAsync(
            empB.Id, LeaveType.Annual, year);
        Assert.NotNull(freshB);
        var expectedB = ExpectedEntitlement(
            new DateTime(year, 6, 15), LeaveType.Annual, 2m, 24, year);
        Assert.Equal(Math.Max(expectedB, 7), freshB!.TotalDays);
        Assert.Equal(7, freshB.UsedDays);

        // OD-3: the previous-year row must remain byte-identical.
        var previousYear = await FreshBalanceAsync(
            empA.Id, LeaveType.Annual, year - 1);
        Assert.NotNull(previousYear);
        Assert.Equal(999, previousYear!.TotalDays);
        Assert.Equal(3, previousYear.UsedDays);

        // OD-8: the eligible employee without a balance row is report
        // only — Apply never creates one.
        Assert.Null(await FreshBalanceAsync(
            empC.Id, LeaveType.Annual, year));
    }

    [Fact]
    public async Task Apply_WritesExactlyOneSummaryAuditEvent()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Annual, year, 10, 5);

        var preview = await _service.PreviewAsync(policy.Id);
        var apply = await _service.ApplyAsync(
            policy.Id,
            ApplyDto(preview.Data!.PreviewToken));

        Assert.True(apply.Success);

        // OD-12: exactly ONE summary event for the whole operation.
        var audits = await RecalculationAuditsAsync();
        var audit = Assert.Single(audits);

        Assert.Equal(nameof(LeavePolicy), audit.EntityName);
        Assert.Equal(policy.Id.ToString(), audit.EntityId);
        Assert.Equal(_fixture.CurrentUser.UserId, audit.UserId);
        Assert.Equal(_fixture.CurrentUser.UserName, audit.UserName);

        var json = audit.NewValues;
        Assert.NotNull(json);
        Assert.Contains("\"Result\":\"Success\"", json);
        Assert.Contains("\"ConfirmedApply\":true", json);
        Assert.Contains("\"ProcessedRowCount\":1", json);
        Assert.Contains("\"ChangedRowCount\":1", json);
        Assert.Contains("\"LeaveType\":\"Annual\"", json);
        Assert.Contains($"\"ConfirmedByUserId\":\"{_fixture.CurrentUser.UserId}\"", json);
    }


    // =========================================================
    // Apply — precondition protection (OD-15)
    // =========================================================

    [Fact]
    public async Task Apply_StalePreviewToken_IsRejected_AndNothingChanges()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Annual, year, 10, 5);

        var preview = await _service.PreviewAsync(policy.Id);
        var staleToken = preview.Data!.PreviewToken;

        // The HR user reviews the preview, then the policy changes
        // underneath (preview precondition broken).
        var trackedPolicy = await _context.LeavePolicies
            .FirstAsync(x => x.Id == policy.Id);
        trackedPolicy.DaysPerMonth = 2.5m;
        await _context.SaveChangesAsync();
        DetachAll();

        var apply = await _service.ApplyAsync(
            policy.Id,
            ApplyDto(staleToken));

        Assert.False(apply.Success);
        Assert.Contains("fresh Preview", apply.Message);

        var fresh = await FreshBalanceAsync(
            employee.Id, LeaveType.Annual, year);
        Assert.NotNull(fresh);
        Assert.Equal(10, fresh!.TotalDays);
        Assert.Equal(5, fresh.UsedDays);

        Assert.Empty(await RecalculationAuditsAsync());
    }


    // =========================================================
    // Apply — all-or-nothing transaction (OD-14 + OD-12 failure)
    // =========================================================

    [Fact]
    public async Task Apply_AuditFailureInsideTransaction_RollsBackAllBalanceChanges()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Annual, year, 10, 5);

        var preview = await _service.PreviewAsync(policy.Id);
        Assert.True(preview.Success);

        // The summary audit write happens INSIDE the transaction
        // (after SaveChanges of the balance updates); failing it must
        // roll back every balance change.
        var faultyService = CreateService(new ThrowingAuditService());

        var apply = await faultyService.ApplyAsync(
            policy.Id,
            ApplyDto(preview.Data!.PreviewToken));

        Assert.False(apply.Success);
        Assert.Contains("rolled back", apply.Message);
        Assert.Contains("No balance was changed", apply.Message);

        // Fresh read: the already-saved balance update was rolled back.
        var fresh = await FreshBalanceAsync(
            employee.Id, LeaveType.Annual, year);
        Assert.NotNull(fresh);
        Assert.Equal(10, fresh!.TotalDays);
        Assert.Equal(5, fresh.UsedDays);

        // OD-12: the failure is still recorded as ONE summary event,
        // written on a fresh scope after the rollback.
        var audits = await RecalculationAuditsAsync();
        var audit = Assert.Single(audits);
        Assert.Equal(nameof(LeavePolicy), audit.EntityName);
        Assert.Equal(policy.Id.ToString(), audit.EntityId);
        Assert.NotNull(audit.NewValues);
        Assert.Contains("\"Result\":\"Failure\"", audit.NewValues);
    }


    // =========================================================
    // Apply — applicability guards (OD-5)
    // =========================================================

    [Fact]
    public async Task Apply_NonBalancePolicy_IsExplicitNoOp_WithZeroWrites()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(
            LeaveType.Marriage, 0m, 3, requiresBalance: false);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Marriage, year, 5, 2);

        var apply = await _service.ApplyAsync(
            policy.Id,
            ApplyDto("non-balance-preview-token"));

        Assert.True(apply.Success);
        Assert.Equal("NoOp", apply.Data!.Result);
        Assert.Equal(0, apply.Data.ProcessedRowCount);
        Assert.Equal(0, apply.Data.EmployeeCount);

        var fresh = await FreshBalanceAsync(
            employee.Id, LeaveType.Marriage, year);
        Assert.NotNull(fresh);
        Assert.Equal(5, fresh!.TotalDays);
        Assert.Equal(2, fresh.UsedDays);

        Assert.Empty(await RecalculationAuditsAsync());
    }

    [Fact]
    public async Task Apply_InactivePolicy_IsRejected_WithZeroWrites()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(
            LeaveType.Sick, 1.5m, 15, isActive: false);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Sick, year, 12, 4);

        var apply = await _service.ApplyAsync(
            policy.Id,
            ApplyDto("inactive-preview-token"));

        Assert.False(apply.Success);
        Assert.Contains("inactive", apply.Message);

        var fresh = await FreshBalanceAsync(
            employee.Id, LeaveType.Sick, year);
        Assert.NotNull(fresh);
        Assert.Equal(12, fresh!.TotalDays);
        Assert.Equal(4, fresh.UsedDays);

        Assert.Empty(await RecalculationAuditsAsync());
    }


    // =========================================================
    // Apply — validator guards (explicit confirmation)
    // =========================================================

    [Fact]
    public async Task Apply_WithoutFreshTokenOrConfirmation_IsRejected()
    {
        var year = DateTime.UtcNow.Year;
        var policy = await CreatePolicyAsync(LeaveType.Annual, 2m, 24);

        var employee = await CreateEmployeeAsync(new DateTime(2020, 3, 1));
        await AddBalanceAsync(
            employee.Id, LeaveType.Annual, year, 10, 5);

        var missingToken = await _service.ApplyAsync(
            policy.Id,
            new RecalculationApplyDto
            {
                PreviewToken = string.Empty,
                ConfirmApply = true
            });

        Assert.False(missingToken.Success);
        Assert.Contains("preview token", missingToken.Message);

        var unconfirmed = await _service.ApplyAsync(
            policy.Id,
            new RecalculationApplyDto
            {
                PreviewToken = "any-token",
                ConfirmApply = false
            });

        Assert.False(unconfirmed.Success);
        Assert.Contains("confirmation", unconfirmed.Message);

        var fresh = await FreshBalanceAsync(
            employee.Id, LeaveType.Annual, year);
        Assert.NotNull(fresh);
        Assert.Equal(10, fresh!.TotalDays);

        Assert.Empty(await RecalculationAuditsAsync());
    }
}
