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
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

// =========================================================
// P3-B - Post-paid overtime linkage: payment reconciliation.
//
// When a payroll (or a whole payroll period) is marked Paid, the
// approved EmployeeOvertime carried into it through a linked
// PayrollAdjustment (SourceOvertimeId) becomes IsPaid = true only
// when that adjustment was actually applied in the payroll being
// paid. Unapplied claims, claims aimed at another payroll period,
// and claims belonging to another employee stay untouched.
//
// InMemory harness follows PayrollOvertimeBoundaryTests.
// =========================================================
public sealed class PayrollOvertimeLinkPaymentTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly PayrollService _service;

    public PayrollOvertimeLinkPaymentTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"payroll-overtime-link-payment-{Guid.NewGuid()}")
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
    // Setup
    // =========================================================

    private sealed record PaymentSetup(
        Employee Employee,
        Employee OtherEmployee,
        PayrollPeriod OriginalPeriod,
        PayrollPeriod TargetPeriod,
        Payroll TargetPayroll,
        EmployeeOvertime AppliedLinked,
        EmployeeOvertime UnappliedLinked,
        EmployeeOvertime OtherPeriodLinked,
        EmployeeOvertime OtherEmployeeLinked,
        EmployeeOvertime ClaimedByPayroll);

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

    private Employee AddEmployee(string tag)
    {
        var userId = $"otlinkpay-{tag}";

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
                Code = $"OLP-{tag}",
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private EmployeeOvertime AddOvertime(
        Employee employee,
        DateTime start)
    {
        var overtime = new EmployeeOvertime
        {
            EmployeeId = employee.Id,
            StartDateTime = start,
            EndDateTime = start.AddHours(1),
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

        _context.EmployeeOvertimes.Add(overtime);
        _context.SaveChanges();

        return overtime;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        PayrollStatus status)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            GrossSalary = 10000m,
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = 0m,
            NetSalary = 10000m,
            Status = status,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private void AddLinkedAdjustment(
        Employee employee,
        PayrollPeriod period,
        EmployeeOvertime overtime,
        bool isApplied)
    {
        _context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Type = AdjustmentType.Bonus,
            Title = $"Overtime - {overtime.StartDateTime:yyyy-MM-dd}",
            Amount = overtime.Amount,
            IsApplied = isApplied,
            SourceOvertimeId = overtime.Id,
        });

        _context.SaveChanges();
    }

    // October overtime claimed by an adjustment aimed at the
    // November payroll; the November payroll is Approved and ready
    // to be paid.
    private PaymentSetup SeedPayment()
    {
        var original = AddPeriod(2026, 10, 1, 31);
        var target = AddPeriod(2026, 11, 1, 30);
        var later = AddPeriod(2026, 12, 1, 31);

        var employee = AddEmployee("main");
        var otherEmployee = AddEmployee("other");

        var targetPayroll = AddPayroll(
            employee,
            target,
            PayrollStatus.Approved);

        var appliedLinked = AddOvertime(
            employee,
            new DateTime(2026, 10, 15, 22, 0, 0));
        var unappliedLinked = AddOvertime(
            employee,
            new DateTime(2026, 10, 16, 22, 0, 0));
        var otherPeriodLinked = AddOvertime(
            employee,
            new DateTime(2026, 10, 17, 22, 0, 0));
        var otherEmployeeLinked = AddOvertime(
            otherEmployee,
            new DateTime(2026, 10, 18, 22, 0, 0));

        // (1) applied claim aimed at the payroll being paid
        AddLinkedAdjustment(
            employee,
            target,
            appliedLinked,
            isApplied: true);

        // (2) claim exists but was never applied in the payroll
        AddLinkedAdjustment(
            employee,
            target,
            unappliedLinked,
            isApplied: false);

        // (3) applied claim aimed at a different payroll period
        AddLinkedAdjustment(
            employee,
            later,
            otherPeriodLinked,
            isApplied: true);

        // (4) applied claim belonging to another employee
        AddLinkedAdjustment(
            otherEmployee,
            target,
            otherEmployeeLinked,
            isApplied: true);

        // (5) overtime claimed through the original PayrollItem path
        var claimedByPayroll = AddOvertime(
            employee,
            new DateTime(2026, 11, 5, 22, 0, 0));

        var item = new PayrollItem
        {
            PayrollId = targetPayroll.Id,
            ItemName = "Overtime",
            Type = SalaryComponentType.Allowance,
            Amount = claimedByPayroll.Amount,
            Source = PayrollItemSource.Overtime,
        };

        _context.PayrollItems.Add(item);
        _context.SaveChanges();

        claimedByPayroll.PayrollItemId = item.Id;
        _context.SaveChanges();

        return new PaymentSetup(
            employee,
            otherEmployee,
            original,
            target,
            targetPayroll,
            appliedLinked,
            unappliedLinked,
            otherPeriodLinked,
            otherEmployeeLinked,
            claimedByPayroll);
    }


    // =========================================================
    // 1. MarkAsPaidAsync - linked overtime paid only when applied
    //    in the payroll being paid
    // =========================================================

    [Fact]
    public async Task MarkAsPaid_MarksOnlyAppliedLinkedOvertime()
    {
        var setup = SeedPayment();

        var result = await _service.MarkAsPaidAsync(
            setup.TargetPayroll.Id,
            "payer-1",
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        // Applied claim in THIS payroll -> paid.
        Assert.True(ReadOvertime(setup.AppliedLinked.Id).IsPaid);

        // Claim never applied in this payroll -> untouched.
        Assert.False(ReadOvertime(setup.UnappliedLinked.Id).IsPaid);

        // Applied claim aimed at another period -> untouched.
        Assert.False(ReadOvertime(setup.OtherPeriodLinked.Id).IsPaid);

        // Applied claim of another employee -> untouched.
        Assert.False(
            ReadOvertime(setup.OtherEmployeeLinked.Id).IsPaid);

        // The pre-existing PayrollItem path still works.
        Assert.True(ReadOvertime(setup.ClaimedByPayroll.Id).IsPaid);

        Assert.Equal(
            PayrollStatus.Paid,
            ReadPayroll(setup.TargetPayroll.Id)!.Status);
    }

    [Fact]
    public async Task MarkAsPaid_AlreadyPaidLinkedOvertime_Succeeds()
    {
        var setup = SeedPayment();

        setup.AppliedLinked.IsPaid = true;
        _context.SaveChanges();

        var result = await _service.MarkAsPaidAsync(
            setup.TargetPayroll.Id,
            "payer-1",
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.True(ReadOvertime(setup.AppliedLinked.Id).IsPaid);
        Assert.False(ReadOvertime(setup.UnappliedLinked.Id).IsPaid);
    }


    // =========================================================
    // 2. MarkPeriodAsPaidAsync - same scoping per payroll
    // =========================================================

    [Fact]
    public async Task MarkPeriodAsPaid_MarksOnlyAppliedLinkedOvertime()
    {
        var setup = SeedPayment();

        var result = await _service.MarkPeriodAsPaidAsync(
            setup.TargetPeriod.Id,
            "payer-2",
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        Assert.True(ReadOvertime(setup.AppliedLinked.Id).IsPaid);
        Assert.False(ReadOvertime(setup.UnappliedLinked.Id).IsPaid);
        Assert.False(ReadOvertime(setup.OtherPeriodLinked.Id).IsPaid);
        Assert.False(
            ReadOvertime(setup.OtherEmployeeLinked.Id).IsPaid);
        Assert.True(ReadOvertime(setup.ClaimedByPayroll.Id).IsPaid);

        Assert.Equal(
            PayrollStatus.Paid,
            ReadPayroll(setup.TargetPayroll.Id)!.Status);
    }


    // =========================================================
    // Seeding helpers
    // =========================================================

    private EmployeeOvertime ReadOvertime(int id) =>
        _context.EmployeeOvertimes
            .AsNoTracking()
            .Single(x => x.Id == id);

    private Payroll? ReadPayroll(int id) =>
        _context.Payrolls
            .AsNoTracking()
            .FirstOrDefault(x => x.Id == id);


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
