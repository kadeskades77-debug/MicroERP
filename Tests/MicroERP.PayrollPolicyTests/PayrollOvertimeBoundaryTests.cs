using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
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
// P3-A - Overtime period boundary.
//
// The overtime selection window must be half-open:
//   [StartDate 00:00, EndDate + 1 day 00:00)
//
//   * overtime on EndDate stays in the period,
//   * overtime at exactly EndDate + 1 day 00:00 is excluded from
//     the previous period and belongs to the next contiguous one,
//   * the boundary overtime is claimed exactly once.
//
// InMemory harness follows PayrollGenerateRegenerateTests.
// =========================================================
public sealed class PayrollOvertimeBoundaryTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly PayrollService _service;

    public PayrollOvertimeBoundaryTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-overtime-boundary-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        _service = new PayrollService(
            _context,
            new PayrollCalculator(),
            new AttendancePayrollCalculator(_context),
            new UnpaidLeavePayrollCalculator(_context),
            new NoopAuditService(),
            new OvertimeCalculationService(_context));
    }

    public void Dispose() => _context.Dispose();

    // =========================================================
    // 1. Overtime on EndDate remains in the same period
    // =========================================================

    [Fact]
    public async Task Generate_OvertimeOnPeriodEndDate_IsIncludedInSamePeriod()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var october = AddPeriod(2027, 10, 1, 31);
        var employee = AddEmployee("boundary-enddate", basic);

        var onEndDate = AddOvertime(
            employee,
            new DateTime(2027, 10, 31, 22, 0, 0),
            amount: 100m);

        AddOvertime(
            employee,
            new DateTime(2027, 11, 1, 0, 0, 0),
            amount: 200m);

        var result = await _service.GeneratePayrollAsync(
            october.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        var payroll = Assert.Single(ReadPayrolls(october.Id));

        Assert.Contains(
            payroll.PayrollItems,
            x =>
                x.Amount == 100m &&
                x.Source == PayrollItemSource.Overtime);

        Assert.Equal(100m, payroll.TotalOvertime);

        var stored = ReadOvertimes();
        Assert.NotNull(
            stored.Single(x => x.Id == onEndDate.Id).PayrollItemId);
    }

    // =========================================================
    // 2. EndDate + 1 day, 00:00 is excluded from the previous period
    // =========================================================

    [Fact]
    public async Task Generate_OvertimeAtEndDatePlusOneMidnight_IsExcludedFromPreviousPeriod()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var october = AddPeriod(2027, 10, 1, 31);
        var employee = AddEmployee("boundary-midnight", basic);

        AddOvertime(
            employee,
            new DateTime(2027, 10, 31, 22, 0, 0),
            amount: 100m);

        var boundary = AddOvertime(
            employee,
            new DateTime(2027, 11, 1, 0, 0, 0),
            amount: 200m);

        var result = await _service.GeneratePayrollAsync(
            october.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        var payroll = Assert.Single(ReadPayrolls(october.Id));

        Assert.DoesNotContain(
            payroll.PayrollItems,
            x => x.Amount == 200m);

        Assert.Equal(100m, payroll.TotalOvertime);

        var stored = ReadOvertimes();
        Assert.Null(
            stored.Single(x => x.Id == boundary.Id).PayrollItemId);
    }

    // =========================================================
    // 3. The boundary overtime is claimed once by the next period
    // =========================================================

    [Fact]
    public async Task Generate_ContiguousNextPeriod_ClaimsBoundaryOvertimeOnce()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var october = AddPeriod(2027, 10, 1, 31);
        var november = AddPeriod(2027, 11, 1, 30);
        var employee = AddEmployee("boundary-next", basic);

        var onEndDate = AddOvertime(
            employee,
            new DateTime(2027, 10, 31, 22, 0, 0),
            amount: 100m);

        var boundary = AddOvertime(
            employee,
            new DateTime(2027, 11, 1, 0, 0, 0),
            amount: 200m);

        var first = await _service.GeneratePayrollAsync(
            october.Id,
            CancellationToken.None);

        Assert.True(first.Success, first.Message);

        var second = await _service.GeneratePayrollAsync(
            november.Id,
            CancellationToken.None);

        Assert.True(second.Success, second.Message);

        var octoberPayroll = Assert.Single(ReadPayrolls(october.Id));
        var novemberPayroll = Assert.Single(ReadPayrolls(november.Id));

        // The boundary overtime is claimed exactly once, by November.
        var allItems = ReadPayrollItems();
        var boundaryItems = allItems
            .Where(x =>
                x.Amount == 200m &&
                x.Source == PayrollItemSource.Overtime)
            .ToList();

        var boundaryItem = Assert.Single(boundaryItems);
        Assert.Equal(novemberPayroll.Id, boundaryItem.PayrollId);

        var stored = ReadOvertimes();

        Assert.Equal(
            boundaryItem.Id,
            stored.Single(x => x.Id == boundary.Id).PayrollItemId);

        // The EndDate overtime stays in October only.
        var endDateItem = Assert.Single(
            allItems,
            x =>
                x.Amount == 100m &&
                x.Source == PayrollItemSource.Overtime);

        Assert.Equal(octoberPayroll.Id, endDateItem.PayrollId);

        Assert.Equal(
            endDateItem.Id,
            stored.Single(x => x.Id == onEndDate.Id).PayrollItemId);

        Assert.Equal(200m, novemberPayroll.TotalOvertime);
        Assert.Equal(100m, octoberPayroll.TotalOvertime);
    }

    // =========================================================
    // Seeding
    // =========================================================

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

    private void AddDefaultPayrollPolicy()
    {
        _context.PayrollPolicys.Add(new PayrollPolicy
        {
            Name = "P3-A Boundary Default",
            IsDefault = true,
            WorkingDays = 22,
            WorkingMinutesPerDay = 480,
            MonthlyFreeMinutes = 0,
        });

        _context.SaveChanges();
    }

    private PayrollPeriod AddPeriod(
        int year,
        int month,
        int startDay,
        int endDay)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(year, month, startDay),
            EndDate = new DateOnly(year, month, endDay),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Employee AddEmployee(string tag, SalaryComponent basic)
    {
        var userId = $"ot-boundary-{tag}";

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
                Code = $"OTB-{tag}",
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        _context.EmployeeBankAccounts.Add(new EmployeeBankAccount
        {
            EmployeeId = employee.Id,
            BankName = "Test Bank",
            AccountNumber = $"ACC-{tag}",
            IsPrimary = true,
            IsActive = true,
        });

        _context.EmployeeSalaryComponents.Add(new EmployeeSalaryComponent
        {
            EmployeeId = employee.Id,
            SalaryComponentId = basic.Id,
            EffectiveFrom = new DateOnly(2024, 1, 1),
            Amount = 10000m,
            IsActiveComponent = true,
        });

        _context.SaveChanges();

        return employee;
    }

    private EmployeeOvertime AddOvertime(
        Employee employee,
        DateTime start,
        decimal amount)
    {
        var overtime = new EmployeeOvertime
        {
            EmployeeId = employee.Id,
            StartDateTime = start,
            EndDateTime = start.AddHours(1),
            TotalMinutes = 60,
            HourlyRate = amount,
            Multiplier = 1.0m,
            Amount = amount,
            Type = OvertimeType.Normal,
            Status = OvertimeStatus.Approved,
            Source = OvertimeSource.Manual,
            IsPaid = false,
            PayrollItemId = null,
        };

        _context.EmployeeOvertimes.Add(overtime);
        _context.SaveChanges();

        return overtime;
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

    private List<EmployeeOvertime> ReadOvertimes() =>
        _context.EmployeeOvertimes
            .AsNoTracking()
            .ToList();

    // =========================================================
    // Audit double - records nothing.
    // =========================================================
    private sealed class NoopAuditService : IAuditService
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
            Task.CompletedTask;
    }
}
