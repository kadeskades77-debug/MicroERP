using AutoMapper;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// P3-A - Allowance reconciliation must not count Overtime-sourced
/// PayrollItems against persisted TotalAllowances (overtime lives in
/// TotalOvertime), while the dedicated overtime check and the net
/// salary arithmetic check stay fully active.
/// </summary>
public sealed class PayrollReconciliationOvertimeTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    private readonly PayrollReportQueries _queries;

    public PayrollReconciliationOvertimeTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-recon-overtime-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        _queries = new PayrollReportQueries(_context, mapper);
    }

    public void Dispose() => _context.Dispose();

    // =========================================================
    // 1. Overtime items do not inflate the allowance sum
    // =========================================================

    [Fact]
    public async Task Reconciliation_OvertimeAllowanceItems_DoNotCauseAllowanceMismatch()
    {
        var department = AddDepartment("REC-OT-OK");
        var employee = AddEmployee("rec-ot-ok", department);
        var period = AddPeriod(2026, 10);

        // Gross 10000 + Overtime 300 - Deductions 50 = Net 10250
        var payroll = AddPayroll(
            employee,
            period,
            gross: 10000m,
            totalAllowances: 500m,
            totalOvertime: 300m,
            totalDeductions: 50m,
            net: 10250m);

        AddItem(
            payroll,
            SalaryComponentType.Allowance,
            PayrollItemSource.SalaryComponent,
            500m);

        AddItem(
            payroll,
            SalaryComponentType.Allowance,
            PayrollItemSource.Overtime,
            300m);

        AddItem(
            payroll,
            SalaryComponentType.Deduction,
            PayrollItemSource.SalaryComponent,
            50m);

        var result = await _queries.GetPayrollReconciliationAsync(
            new PayrollReconciliationFilterDto
            {
                PayrollPeriodId = period.Id,
            });

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.DoesNotContain(
            data.Issues,
            x => x.Code == "ITEM_ALLOWANCE_MISMATCH");

        Assert.DoesNotContain(
            data.Issues,
            x => x.Code == "ITEM_OVERTIME_MISMATCH");

        Assert.DoesNotContain(
            data.Issues,
            x => x.Code == "ITEM_DEDUCTION_MISMATCH");

        Assert.DoesNotContain(
            data.Issues,
            x => x.Code == "ARITH_NET_MISMATCH");

        var item = Assert.Single(data.Employees);

        Assert.True(item.ItemCheck!.AllowancesMatch);
        Assert.True(item.ItemCheck.OvertimeMatch);
        Assert.True(item.ItemCheck.DeductionsMatch);
        Assert.True(item.ArithmeticCheck!.IsMatch);

        // The overtime amount is still measured against TotalOvertime.
        Assert.Equal(300m, item.ItemCheck.SumOfOvertimeItems);
        Assert.Equal(500m, item.ItemCheck.SumOfAllowanceItems);
    }

    // =========================================================
    // 2. Overtime / net mismatches remain detected
    // =========================================================

    [Fact]
    public async Task Reconciliation_OvertimeAndNetMismatches_RemainDetected()
    {
        var department = AddDepartment("REC-OT-BAD");
        var employee = AddEmployee("rec-ot-bad", department);
        var period = AddPeriod(2026, 11);

        // Tampered: TotalOvertime 999 vs overtime items 300, and
        // NetSalary 10000 instead of 10000 + 999 - 0 = 10999.
        var payroll = AddPayroll(
            employee,
            period,
            gross: 10000m,
            totalAllowances: 500m,
            totalOvertime: 999m,
            totalDeductions: 0m,
            net: 10000m);

        AddItem(
            payroll,
            SalaryComponentType.Allowance,
            PayrollItemSource.SalaryComponent,
            500m);

        AddItem(
            payroll,
            SalaryComponentType.Allowance,
            PayrollItemSource.Overtime,
            300m);

        var result = await _queries.GetPayrollReconciliationAsync(
            new PayrollReconciliationFilterDto
            {
                PayrollPeriodId = period.Id,
            });

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Contains(
            data.Issues,
            x => x.Code == "ITEM_OVERTIME_MISMATCH");

        Assert.Contains(
            data.Issues,
            x => x.Code == "ARITH_NET_MISMATCH");

        // The allowance check still passes: 500 vs 500.
        Assert.DoesNotContain(
            data.Issues,
            x => x.Code == "ITEM_ALLOWANCE_MISMATCH");

        var item = Assert.Single(data.Employees);

        Assert.False(item.ItemCheck!.OvertimeMatch);
        Assert.True(item.ItemCheck.AllowancesMatch);
        Assert.False(item.ArithmeticCheck!.IsMatch);
    }

    // =========================================================
    // Seeding
    // =========================================================

    private Department AddDepartment(string code)
    {
        var department = new Department
        {
            Code = code,
            NameAr = code,
            NameEn = code,
        };

        _context.Departments.Add(department);
        _context.SaveChanges();

        return department;
    }

    private Employee AddEmployee(string userId, Department department)
    {
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = userId,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            DepartmentId = department.Id,
            Department = department,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private PayrollPeriod AddPeriod(int year, int month)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = PayrollPeriodStatus.Open,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(year, month, DateTime.DaysInMonth(year, month)),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        decimal gross,
        decimal totalAllowances,
        decimal totalOvertime,
        decimal totalDeductions,
        decimal net)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Status = PayrollStatus.Paid,
            GrossSalary = gross,
            TotalAllowances = totalAllowances,
            TotalOvertime = totalOvertime,
            TotalDeductions = totalDeductions,
            NetSalary = net,
            BankName = "Test Bank",
            BankAccountNumber = "ACC-REC-OT",
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private void AddItem(
        Payroll payroll,
        SalaryComponentType type,
        PayrollItemSource source,
        decimal amount)
    {
        _context.PayrollItems.Add(new PayrollItem
        {
            PayrollId = payroll.Id,
            ItemName = $"{source} {type}",
            Amount = amount,
            Type = type,
            Source = source,
        });

        _context.SaveChanges();
    }
}
