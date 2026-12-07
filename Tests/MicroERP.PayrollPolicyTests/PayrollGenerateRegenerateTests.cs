using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

// =========================================================
// P1 - Payroll Generate / Regenerate data safety.
//
// These facts cover the rules that do NOT need a real relational
// transaction:
//   * the period wide all-or-nothing status gate,
//   * the read-only pre-flight rejections (bank / invalid input),
//   * the "skip employees without components" rule - P2 rule D made
//     it apply to EVERY active employee (an owner of an existing row
//     is skipped too, keeping its row untouched, counted only in
//     SkippedCount - never invalid input, never a rejection),
//   * "no success 'Generate Payroll' audit row on rejection" (P2
//     writes a separate rejected-attempt action instead).
//
// InMemory is deliberately NOT used here to prove rollback: ignored
// InMemory transactions never roll anything back. Real rollback is
// proved by MicroERP.ConcurrencyTests on LocalDB.
// =========================================================
public sealed class PayrollGenerateRegenerateTests : IDisposable
{
    private const int Year = 2027;

    private const int Month = 10;

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly RecordingAuditService _audit;

    private readonly PayrollService _service;

    public PayrollGenerateRegenerateTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-generate-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        _audit = new RecordingAuditService();

        _service = new PayrollService(
            _context,
            new PayrollCalculator(),
            new AttendancePayrollCalculator(_context),
            new UnpaidLeavePayrollCalculator(_context),
            _audit,
            new OvertimeCalculationService(_context));
    }

    public void Dispose() => _context.Dispose();

    // =========================================================
    // 1. All-or-nothing status gate
    // =========================================================

    [Fact]
    public async Task Generate_ExistingCalculatedPayroll_RebuildsRow()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "recalc",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var existing = AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Calculated,
            netSalary: 7777m);

        var seededItemIds = ReadPayrollItems().Select(x => x.Id).ToList();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(PayrollStatus.Calculated, payroll.Status);

        // The seeded 7777 row and its two seeded items were deleted and
        // rebuilt from the salary components in one pass.
        Assert.NotEqual(7777m, payroll.NetSalary);
        Assert.Equal(10000m, payroll.NetSalary);
        Assert.Single(payroll.PayrollItems);

        var rebuiltItems = ReadPayrollItems();
        Assert.Single(rebuiltItems);
        Assert.DoesNotContain(
            rebuiltItems,
            x => seededItemIds.Contains(x.Id));
        Assert.Equal(existing.EmployeeId, payroll.EmployeeId);
    }

    [Fact]
    public async Task Generate_ExistingApprovedPayroll_RejectsWholePeriodUnchanged()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "approved",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var existing = AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Approved,
            netSalary: 7777m);
        existing.ApprovedOn = new DateTime(2026, 10, 20, 8, 0, 0);
        _context.SaveChanges();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("not in Calculated status", result.Message);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(existing.Id, payroll.Id);
        Assert.Equal(PayrollStatus.Approved, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);
        Assert.Equal(new DateTime(2026, 10, 20, 8, 0, 0), payroll.ApprovedOn);
        Assert.Equal(2, payroll.PayrollItems.Count);
        Assert.Equal(2, ReadPayrollItems().Count);
    }

    [Fact]
    public async Task Generate_ExistingDraftPayroll_RejectsWholePeriodUnchanged()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "draft",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var existing = AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Draft,
            netSalary: 5555m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(existing.Id, payroll.Id);
        Assert.Equal(PayrollStatus.Draft, payroll.Status);
        Assert.Equal(5555m, payroll.NetSalary);
        Assert.Equal(2, payroll.PayrollItems.Count);
        Assert.Equal(2, ReadPayrollItems().Count);
    }

    [Fact]
    public async Task Generate_ExistingPaidPayroll_RejectsWholePeriodUnchanged()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "paid",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var existing = AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Paid,
            netSalary: 4444m);
        existing.PaidOn = new DateTime(2026, 10, 25, 12, 0, 0);
        _context.SaveChanges();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(existing.Id, payroll.Id);
        Assert.Equal(PayrollStatus.Paid, payroll.Status);
        Assert.Equal(4444m, payroll.NetSalary);
        Assert.Equal(new DateTime(2026, 10, 25, 12, 0, 0), payroll.PaidOn);
        Assert.Equal(2, payroll.PayrollItems.Count);
        Assert.Equal(2, ReadPayrollItems().Count);
    }

    [Fact]
    public async Task Generate_MixedPaidAndCalculated_RejectsAndLeavesBothRowsUntouched()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();

        var first = AddEmployee(
            "mixed-a",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        var second = AddEmployee(
            "mixed-b",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var calculated = AddExistingPayroll(
            period,
            first,
            PayrollStatus.Calculated,
            netSalary: 7777m);
        var paid = AddExistingPayroll(
            period,
            second,
            PayrollStatus.Paid,
            netSalary: 4444m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("not in Calculated status", result.Message);

        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(2, payrolls.Count);

        var keptCalculated = Assert.Single(
            payrolls, x => x.Id == calculated.Id);
        var keptPaid = Assert.Single(payrolls, x => x.Id == paid.Id);

        Assert.Equal(PayrollStatus.Calculated, keptCalculated.Status);
        Assert.Equal(7777m, keptCalculated.NetSalary);
        Assert.Equal(2, keptCalculated.PayrollItems.Count);

        Assert.Equal(PayrollStatus.Paid, keptPaid.Status);
        Assert.Equal(4444m, keptPaid.NetSalary);
        Assert.Equal(2, keptPaid.PayrollItems.Count);

        Assert.Equal(4, ReadPayrollItems().Count);
    }

    [Fact]
    public async Task Generate_NoExistingPayrolls_FirstTimeGenerationSucceeds()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "first-time",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(PayrollStatus.Calculated, payroll.Status);
        Assert.Equal(10000m, payroll.NetSalary);
        Assert.Contains("Generated: 1", result.Message);
    }

    [Fact]
    public async Task Generate_ClosedPeriod_IsRejected()
    {
        var period = AddPeriod(PayrollPeriodStatus.Closed);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("Payroll period is already closed.", result.Message);
        Assert.Empty(ReadPayrolls(period.Id));
    }

    // =========================================================
    // 2. Pre-flight input validation is read-only and precedes mutation
    // =========================================================

    [Fact]
    public async Task Generate_ExistingPayrollWithoutComponents_SkipsRowAndKeepsIt()
    {
        // P2 rule D: no active salary component is a SKIP for every
        // active employee - including one that already owns a payroll
        // row. It is never invalid input and never rejects the
        // operation; the owned row stays exactly as it was.
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();

        var rebuildable = AddEmployee(
            "with-components",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        var broken = AddEmployee(
            "no-components",
            withComponents: false,
            withBankAccount: true,
            basic: basic);

        var healthy = AddExistingPayroll(
            period,
            rebuildable,
            PayrollStatus.Calculated,
            netSalary: 7777m);
        var brokenPayroll = AddExistingPayroll(
            period,
            broken,
            PayrollStatus.Calculated,
            netSalary: 6666m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Generated: 1", result.Message);
        Assert.Contains("Skipped: 1", result.Message);
        Assert.Contains("Replaced: 1", result.Message);

        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(2, payrolls.Count);

        // The healthy owner was rebuilt from its salary components.
        var rebuilt = Assert.Single(
            payrolls, x => x.EmployeeId == rebuildable.Id);
        Assert.Equal(10000m, rebuilt.NetSalary);
        Assert.Single(rebuilt.PayrollItems);
        Assert.NotEqual(healthy.Id, rebuilt.Id);

        // The skipped owner kept its original row, untouched.
        var kept = Assert.Single(
            payrolls, x => x.Id == brokenPayroll.Id);
        Assert.Equal(6666m, kept.NetSalary);
        Assert.Equal(2, kept.PayrollItems.Count);

        // 2 seeded items of the skipped row + 1 rebuilt item.
        Assert.Equal(3, ReadPayrollItems().Count);
    }

    [Fact]
    public async Task Generate_EmployeeWithoutComponentsAndNoPayroll_IsStillSkipped()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();

        AddEmployee(
            "kept",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        AddEmployee(
            "skipped",
            withComponents: false,
            withBankAccount: true,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Generated: 1", result.Message);
        Assert.Contains("Skipped: 1", result.Message);
        Assert.Single(ReadPayrolls(period.Id));
    }

    [Fact]
    public async Task Generate_MissingBankAccount_RejectsAndKeepsOtherPayrollIntact()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();

        var banked = AddEmployee(
            "banked",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        AddEmployee(
            "unbanked",
            withComponents: true,
            withBankAccount: false,
            basic: basic);

        var kept = AddExistingPayroll(
            period,
            banked,
            PayrollStatus.Calculated,
            netSalary: 7777m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("does not have an active primary bank account", result.Message);

        var payroll = Assert.Single(ReadPayrolls(period.Id));

        Assert.Equal(kept.Id, payroll.Id);
        Assert.Equal(PayrollStatus.Calculated, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);
        Assert.Equal(2, payroll.PayrollItems.Count);
        Assert.Equal(2, ReadPayrollItems().Count);
    }

    // =========================================================
    // 3. Rejection never writes a "Generate Payroll" audit row
    // =========================================================

    [Fact]
    public async Task Generate_Rejection_WritesNoGeneratePayrollAuditRow()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "audit",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Approved,
            netSalary: 7777m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.DoesNotContain(
            _audit.Entries,
            x => x.Action == "Generate Payroll");
    }

    // =========================================================
    // Seeding
    // =========================================================

    private PayrollPeriod AddPeriod(
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = Year,
            Month = Month,
            Status = status,
            StartDate = new DateOnly(Year, Month, 1),
            EndDate = new DateOnly(Year, Month, 31),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private void AddDefaultPayrollPolicy()
    {
        _context.PayrollPolicys.Add(new PayrollPolicy
        {
            Name = "P1 Generate Default",
            IsDefault = true,
            WorkingDays = 22,
            WorkingMinutesPerDay = 480,
            MonthlyFreeMinutes = 0,
        });

        _context.SaveChanges();
    }

    private SalaryComponent AddBasicComponent()
    {
        var component = new SalaryComponent
        {
            NameAr = "Basic Salary",
            NameEn = "Basic Salary",
            Code = SalaryComponentCodes.Basic,
            Type = SalaryComponentType.Basic,
            CalculationType = CalculationType.FixedAmount,
        };

        _context.SalaryComponents.Add(component);
        _context.SaveChanges();

        return component;
    }

    private void AddOvertimeComponent()
    {
        _context.SalaryComponents.Add(new SalaryComponent
        {
            NameAr = "Overtime",
            NameEn = "Overtime",
            Code = SalaryComponentCodes.Overtime,
            Type = SalaryComponentType.Allowance,
            CalculationType = CalculationType.FixedAmount,
        });

        _context.SaveChanges();
    }

    private Employee AddEmployee(
        string tag,
        bool withComponents,
        bool withBankAccount,
        SalaryComponent? basic)
    {
        var userId = $"generate-{tag}";

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = new ApplicationUser
            {
                Id = userId,
                UserName = userId,
                FullName = userId,
            },
            Department = new Department
            {
                Code = $"GEN-{tag}",
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        if (withBankAccount)
        {
            _context.EmployeeBankAccounts.Add(new EmployeeBankAccount
            {
                EmployeeId = employee.Id,
                BankName = "Test Bank",
                AccountNumber = $"ACC-{tag}",
                IsPrimary = true,
                IsActive = true,
            });
        }

        if (withComponents && basic is not null)
        {
            _context.EmployeeSalaryComponents.Add(new EmployeeSalaryComponent
            {
                EmployeeId = employee.Id,
                SalaryComponentId = basic.Id,
                EffectiveFrom = new DateOnly(2024, 1, 1),
                Amount = 10000m,
                IsActiveComponent = true,
            });
        }

        _context.SaveChanges();

        return employee;
    }

    private Payroll AddExistingPayroll(
        PayrollPeriod period,
        Employee employee,
        PayrollStatus status,
        decimal netSalary)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Status = status,
            GrossSalary = netSalary,
            TotalAllowances = 0m,
            TotalDeductions = 0m,
            NetSalary = netSalary,
            BankName = "Test Bank",
            BankAccountNumber = $"ACC-{employee.Id}",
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

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private List<Payroll> ReadPayrolls(int periodId) =>
        _context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .Where(x => x.PayrollPeriodId == periodId)
            .ToList();

    private List<PayrollItem> ReadPayrollItems() =>
        _context.PayrollItems
            .AsNoTracking()
            .ToList();

    // =========================================================
    // Capturing audit double - records every LogAsync call.
    // =========================================================
    private sealed class RecordingAuditService : IAuditService
    {
        public List<(string Action, string EntityName, string? EntityId)>
            Entries { get; } = new();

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
            CancellationToken cancellationToken = default)
        {
            Entries.Add((action, entityName, entityId));

            return Task.CompletedTask;
        }
    }
}
