using System.Text.Json;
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
// P2 - Server derived Generate / Regenerate mode, deterministic
// reason precedence, and the mode derived audit actions.
//
// Covered requirements:
//   1. Mode is derived ONCE at period scope (0 records -> Generate,
//      >= 1 -> Regenerate); the caller never sends it.
//   3. U-6: a newly active employee without a prior payroll row is
//      created by a Regenerate run.
//   4/6. The service returns EXACTLY ONE deterministic reason in the
//      approved precedence order:
//      PeriodNotFound > PeriodClosed > InvalidDates >
//      BlockingStatuses > NoActiveEmployees > invalid input.
//   5. Invalid employee input rejects the whole operation with no
//      partial processing (no row is created).
//   7. Success writes exactly one mode derived audit row
//      ("Generate Payroll" / "Regenerate Payroll") with the counts.
//   8. A rejected attempt writes exactly one rejected-attempt audit
//      row (separate action name, Outcome=Rejected, Modified=false)
//      and never the success action.
//
// Real rollback coupling of the rejected audit is proved on LocalDB
// by MicroERP.ConcurrencyTests.PayrollRejectedAuditPersistenceTests.
// =========================================================
public sealed class PayrollGenerateRegenerateP2Tests : IDisposable
{
    private const int Year = 2027;

    private const int Month = 10;

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly RecordingAuditService _audit;

    private readonly PayrollService _service;

    public PayrollGenerateRegenerateP2Tests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-generate-p2-{Guid.NewGuid()}")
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
    // 1. Server derived mode + success audit payload
    // =========================================================

    [Fact]
    public async Task Generate_NoExistingRecords_WritesGenerateSuccessAuditWithCounts()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "gen-audit",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Generated: 1", result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateSuccessAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal("Generate", payload.GetProperty("Mode").GetString());
        Assert.Equal(
            period.Id,
            payload.GetProperty("PeriodId").GetInt32());
        Assert.Equal(
            "10/2027",
            payload.GetProperty("Period").GetString());
        Assert.Equal(1, payload.GetProperty("CreatedCount").GetInt32());
        Assert.Equal(0, payload.GetProperty("ReplacedCount").GetInt32());
        Assert.Equal(0, payload.GetProperty("SkippedCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorCalculatedCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorDraftCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorApprovedCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorPaidCount").GetInt32());
    }

    [Fact]
    public async Task Regenerate_AllCalculated_WritesRegenerateSuccessAuditWithPriorCounts()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "regen-audit",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Calculated,
            netSalary: 7777m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Replaced: 1", result.Message);

        // The row was rebuilt from the salary components.
        var payroll = Assert.Single(ReadPayrolls(period.Id));
        Assert.Equal(10000m, payroll.NetSalary);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.RegenerateSuccessAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Regenerate",
            payload.GetProperty("Mode").GetString());

        // The recalculated row counts as Created (pre-P2 semantics):
        // Created = rows written - the success message still says
        // "Generated:" - and Replaced = subset that replaced a prior
        // row, so first-time creations = Created - Replaced.
        Assert.Equal(1, payload.GetProperty("CreatedCount").GetInt32());
        Assert.Equal(1, payload.GetProperty("ReplacedCount").GetInt32());
        Assert.Equal(0, payload.GetProperty("SkippedCount").GetInt32());
        Assert.Equal(
            1,
            payload.GetProperty("PriorCalculatedCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorDraftCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorApprovedCount").GetInt32());
        Assert.Equal(
            0,
            payload.GetProperty("PriorPaidCount").GetInt32());
    }

    // =========================================================
    // 2. U-6 backfill inside a Regenerate run
    // =========================================================

    [Fact]
    public async Task Regenerate_BackfillsActiveEmployeeWithoutPriorPayrollRow()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();

        var owner = AddEmployee(
            "regen-owner",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        var newcomer = AddEmployee(
            "regen-new",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        AddExistingPayroll(
            period,
            owner,
            PayrollStatus.Calculated,
            netSalary: 7777m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        // Generated counts every written row (backfilled + recalculated
        // owner), Replaced counts the recalculated one.
        Assert.Contains("Generated: 2", result.Message);
        Assert.Contains("Replaced: 1", result.Message);

        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(2, payrolls.Count);

        var backfilled = Assert.Single(
            payrolls, x => x.EmployeeId == newcomer.Id);
        Assert.Equal(10000m, backfilled.NetSalary);
        Assert.Equal(
            PayrollStatus.Calculated,
            backfilled.Status);

        var replaced = Assert.Single(
            payrolls, x => x.EmployeeId == owner.Id);
        Assert.Equal(10000m, replaced.NetSalary);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.RegenerateSuccessAction,
            entry.Action);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Regenerate",
            payload.GetProperty("Mode").GetString());
        Assert.Equal(2, payload.GetProperty("CreatedCount").GetInt32());
        Assert.Equal(1, payload.GetProperty("ReplacedCount").GetInt32());
        Assert.Equal(0, payload.GetProperty("SkippedCount").GetInt32());
    }

    // =========================================================
    // 3. Blocking statuses: whole period rejected, rejected audit,
    //    zero mutation
    // =========================================================

    [Fact]
    public async Task Regenerate_ApprovedBlocker_WritesRejectedAuditAndKeepsRowsUnchanged()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "blocker",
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
        Assert.Equal(
            PayrollGenerationReasons.BlockingStatuses,
            result.Message);

        var payroll = Assert.Single(ReadPayrolls(period.Id));
        Assert.Equal(existing.Id, payroll.Id);
        Assert.Equal(PayrollStatus.Approved, payroll.Status);
        Assert.Equal(7777m, payroll.NetSalary);
        Assert.Equal(
            new DateTime(2026, 10, 20, 8, 0, 0),
            payroll.ApprovedOn);
        Assert.Equal(2, payroll.PayrollItems.Count);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.RegenerateRejectedAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Regenerate",
            payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Equal(
            PayrollGenerationReasons.BlockingStatuses,
            payload.GetProperty("Reason").GetString());
        Assert.Equal(
            "10/2027",
            payload.GetProperty("Period").GetString());
    }

    // =========================================================
    // 4. Invalid input: whole operation rejected, no partial
    //    processing, rejected audit
    // =========================================================

    [Fact]
    public async Task Generate_MissingBankAccount_WritesRejectedAuditAndCreatesNothing()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "unbanked-p2",
            withComponents: true,
            withBankAccount: false,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "does not have an active primary bank account",
            result.Message);

        // No partial processing: nothing was created.
        Assert.Empty(ReadPayrolls(period.Id));
        Assert.Empty(ReadPayrollItems());

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateRejectedAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal("Generate", payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Contains(
            "bank account",
            payload.GetProperty("Reason").GetString());
        Assert.Equal(
            "10/2027",
            payload.GetProperty("Period").GetString());
    }

    // =========================================================
    // 5. Rule D employees are counted in the success payload
    // =========================================================

    [Fact]
    public async Task Generate_WithoutComponents_CountsSkippedInSuccessAudit()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "counted-created",
            withComponents: true,
            withBankAccount: true,
            basic: basic);
        AddEmployee(
            "counted-skipped",
            withComponents: false,
            withBankAccount: true,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Generated: 1", result.Message);
        Assert.Contains("Skipped: 1", result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateSuccessAction,
            entry.Action);

        var payload = PayloadOf(entry);
        Assert.Equal("Generate", payload.GetProperty("Mode").GetString());
        Assert.Equal(1, payload.GetProperty("CreatedCount").GetInt32());
        Assert.Equal(0, payload.GetProperty("ReplacedCount").GetInt32());
        Assert.Equal(1, payload.GetProperty("SkippedCount").GetInt32());
    }

    // =========================================================
    // 6. Deterministic reason precedence
    // =========================================================

    [Fact]
    public async Task Generate_NonExistingPeriod_ReturnsPeriodNotFoundReason()
    {
        var result = await _service.GeneratePayrollAsync(
            999999,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.PeriodNotFound,
            result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateRejectedAction,
            entry.Action);
        Assert.Equal("999999", entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal("Generate", payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Equal(
            JsonValueKind.Null,
            payload.GetProperty("Period").ValueKind);
    }

    [Fact]
    public async Task Generate_ClosedPeriodWithBlockingRecords_ReturnsPeriodClosedReason()
    {
        // Closed (reason 2) must win over a Draft record (reason 4).
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod(PayrollPeriodStatus.Closed);
        var employee = AddEmployee(
            "closed-blocker",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Draft,
            netSalary: 5555m);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.PeriodClosed,
            result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.RegenerateRejectedAction,
            entry.Action);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Regenerate",
            payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
    }

    [Fact]
    public async Task Generate_InvalidDatesWithoutEmployees_ReturnsInvalidDatesReason()
    {
        // Invalid dates (reason 3) must win over NoActiveEmployees
        // (reason 5): this period has no employees at all.
        var period = new PayrollPeriod
        {
            Year = Year,
            Month = Month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(Year, Month, 31),
            EndDate = new DateOnly(Year, Month, 1),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.InvalidDates,
            result.Message);
        Assert.NotEqual(
            PayrollGenerationReasons.NoActiveEmployees,
            result.Message);
    }

    [Fact]
    public async Task Regenerate_BlockingRecordsWithoutActiveEmployees_ReturnsBlockingStatusesReason()
    {
        // Blocking statuses (reason 4) must win over
        // NoActiveEmployees (reason 5).
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        var employee = AddEmployee(
            "deactivated",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        AddExistingPayroll(
            period,
            employee,
            PayrollStatus.Draft,
            netSalary: 5555m);

        employee.IsActive = false;
        _context.SaveChanges();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.BlockingStatuses,
            result.Message);
        Assert.NotEqual(
            PayrollGenerationReasons.NoActiveEmployees,
            result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.RegenerateRejectedAction,
            entry.Action);
    }

    [Fact]
    public async Task Generate_NoActiveEmployees_ReturnsNoActiveEmployeesReason()
    {
        var period = AddPeriod();

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(
            PayrollGenerationReasons.NoActiveEmployees,
            result.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateRejectedAction,
            entry.Action);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "10/2027",
            payload.GetProperty("Period").GetString());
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
            Name = "P2 Generate Default",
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
        var userId = $"generate-p2-{tag}";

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
                Code = $"GP2-{tag}",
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

    private static JsonElement PayloadOf(AuditCall entry)
    {
        Assert.NotNull(entry.NewValues);

        using var document = JsonDocument.Parse(entry.NewValues!);

        return document.RootElement.Clone();
    }

    // =========================================================
    // Capturing audit double - records every LogAsync call including
    // the serialized payload (exactly what AuditService persists).
    // =========================================================
    private sealed record AuditCall(
        string Action,
        string EntityName,
        string? EntityId,
        string? NewValues);

    private sealed class RecordingAuditService : IAuditService
    {
        public List<AuditCall> Entries { get; } = new();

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
            Entries.Add(new AuditCall(
                action,
                entityName,
                entityId,
                newValues is null
                    ? null
                    : JsonSerializer.Serialize(newValues)));

            return Task.CompletedTask;
        }
    }
}
