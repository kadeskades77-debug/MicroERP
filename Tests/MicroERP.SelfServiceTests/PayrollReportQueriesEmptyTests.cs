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
/// D2 (empty payroll data contract): an existing payroll period or year with
/// no payroll records is a normal empty-data state and must return a
/// successful empty/zero payload, while a nonexistent period id must remain
/// a failure. Uses the established EF InMemory test infrastructure; no
/// application database is touched.
/// </summary>
public sealed class PayrollReportQueriesEmptyTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;

    public PayrollReportQueriesEmptyTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-report-empty-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        _queries = new PayrollReportQueries(_context, mapper);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // =========================================================
    // Seed helpers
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

    private PayrollPeriod AddPeriod(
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
            EndDate = new DateOnly(year, month, 28),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        decimal gross,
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
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = gross - net,
            NetSalary = net,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    // =========================================================
    // Statistics — empty data (D2)
    // =========================================================

    [Fact]
    public async Task Statistics_ExistingPeriodWithNoRows_ReturnsSuccessWithZeroPayload()
    {
        var period = AddPeriod(2026, 10);

        var result = await _queries.GetPayrollStatisticsAsync(
            new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(period.Id, result.Data!.PayrollPeriodId);
        Assert.Equal("10/2026", result.Data.Period);
        Assert.Equal(0, result.Data.EmployeesCount);
        Assert.Equal(0, result.Data.DraftEmployeesCount);
        Assert.Equal(0, result.Data.CalculatedEmployeesCount);
        Assert.Equal(0, result.Data.ApprovedEmployeesCount);
        Assert.Equal(0, result.Data.PaidEmployeesCount);
        Assert.Equal(0m, result.Data.TotalGrossSalary);
        Assert.Equal(0m, result.Data.TotalNetSalary);
        Assert.Equal(0m, result.Data.TotalDeductions);
        Assert.Equal(0m, result.Data.AverageNetSalary);
        Assert.Equal(0m, result.Data.HighestNetSalary);
        Assert.Equal(0m, result.Data.LowestNetSalary);
    }

    [Fact]
    public async Task Statistics_NonexistentPeriod_ReturnsFailure()
    {
        var result = await _queries.GetPayrollStatisticsAsync(
            new PayrollStatisticsFilterDto { PayrollPeriodId = 999999 });

        Assert.False(result.Success);
        Assert.Equal("Payroll period not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Statistics_PeriodWithRows_UnchangedCalculation()
    {
        var department = AddDepartment("D1");
        var employee = AddEmployee("u-stat-1", department);
        var period = AddPeriod(2026, 9);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var result = await _queries.GetPayrollStatisticsAsync(
            new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.EmployeesCount);
        Assert.Equal(1, result.Data.PaidEmployeesCount);
        Assert.Equal(1000m, result.Data.TotalGrossSalary);
        Assert.Equal(800m, result.Data.TotalNetSalary);
        Assert.Equal(800m, result.Data.AverageNetSalary);
        Assert.Equal(800m, result.Data.HighestNetSalary);
        Assert.Equal(800m, result.Data.LowestNetSalary);
    }

    // =========================================================
    // Trend — empty data (D2)
    // =========================================================

    [Fact]
    public async Task Trend_YearWithNoPayrolls_ReturnsSuccessWithEmptyList()
    {
        // An existing period proves the year is a valid scope; with no
        // payroll rows the trend must still be a successful empty result.
        AddPeriod(2026, 11);

        var result = await _queries.GetPayrollTrendAsync(
            new PayrollTrendFilterDto { Year = 2026 });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task Trend_YearWithPayrolls_UnchangedGrouping()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("u-trend-1", department);
        var period = AddPeriod(2026, 8);
        AddPayroll(employee, period, gross: 500m, net: 400m);

        var result = await _queries.GetPayrollTrendAsync(
            new PayrollTrendFilterDto { Year = 2026 });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        var entry = Assert.Single(result.Data!);
        Assert.Equal(period.Id, entry.PayrollPeriodId);
        Assert.Equal("08/2026", entry.Period);
        Assert.Equal(500m, entry.TotalGrossSalary);
        Assert.Equal(400m, entry.TotalNetSalary);
    }

    // =========================================================
    // Summary — empty data (D2)
    // =========================================================

    [Fact]
    public async Task Summary_ExistingPeriodWithNoRows_ReturnsSuccessWithZeroPayload()
    {
        var period = AddPeriod(2026, 7);

        var result = await _queries.GetPayrollSummaryAsync(
            new PayrollSummaryFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2026, result.Data!.Year);
        Assert.Equal(7, result.Data.Month);
        Assert.Empty(result.Data.Payrolls);
        Assert.Equal(0, result.Data.EmployeesCount);
        Assert.Equal(0m, result.Data.TotalGrossSalary);
        Assert.Equal(0m, result.Data.TotalNetSalary);
        Assert.Equal(0m, result.Data.TotalDeductions);
    }

    [Fact]
    public async Task Summary_NonexistentPeriod_ReturnsFailure()
    {
        var result = await _queries.GetPayrollSummaryAsync(
            new PayrollSummaryFilterDto { PayrollPeriodId = 999999 });

        Assert.False(result.Success);
        Assert.Equal("Payroll period was not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Summary_PeriodWithRows_UnchangedDistinctEmployeeCount()
    {
        var department = AddDepartment("D3");
        var employee = AddEmployee("u-sum-1", department);
        var period = AddPeriod(2026, 6);
        AddPayroll(employee, period, gross: 1000m, net: 750m);

        var result = await _queries.GetPayrollSummaryAsync(
            new PayrollSummaryFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        // Summary counts distinct employees (existing definition preserved).
        Assert.Equal(1, result.Data!.EmployeesCount);
        Assert.Single(result.Data.Payrolls);
        Assert.Equal(1000m, result.Data.TotalGrossSalary);
        Assert.Equal(750m, result.Data.TotalNetSalary);
    }

    // =========================================================
    // Adjustments — empty data (D2)
    // =========================================================

    [Fact]
    public async Task Adjustments_ExistingPeriodWithNoRows_ReturnsSuccessWithEmptyList()
    {
        var period = AddPeriod(2026, 12);

        var result = await _queries.GetAdjustmentReportAsync(
            new AdjustmentReportFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task Adjustments_NonexistentPeriod_ReturnsFailure()
    {
        var result = await _queries.GetAdjustmentReportAsync(
            new AdjustmentReportFilterDto { PayrollPeriodId = 999999 });

        Assert.False(result.Success);
        Assert.Equal("Payroll period not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Adjustments_PeriodWithRows_UnchangedProjection()
    {
        var department = AddDepartment("D4");
        var employee = AddEmployee("u-adj-1", department);
        var period = AddPeriod(2026, 11);
        AddAdjustment(employee, period, title: "Attendance bonus", amount: 150m);

        var result = await _queries.GetAdjustmentReportAsync(
            new AdjustmentReportFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        var row = Assert.Single(result.Data!);
        Assert.Equal("Attendance bonus", row.Title);
        Assert.Equal(150m, row.Amount);
        Assert.Equal(employee.Id, row.EmployeeId);
    }

    // =========================================================
    // Bank transfer — empty data (D2)
    // =========================================================

    [Fact]
    public async Task BankTransfer_ExistingPeriodWithNoRows_ReturnsSuccessWithEmptyPayload()
    {
        var period = AddPeriod(2026, 12);

        var result = await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(period.Id, result.Data!.PayrollPeriodId);
        Assert.Equal(0, result.Data.EmployeesCount);
        Assert.Equal(0m, result.Data.TotalTransferAmount);
        Assert.Empty(result.Data.Employees);
    }

    [Fact]
    public async Task BankTransfer_NonexistentPeriod_ReturnsFailure()
    {
        var result = await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = 999999 });

        Assert.False(result.Success);
        Assert.Equal("Payroll period not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task BankTransfer_PeriodWithPayrolls_UnchangedTotals()
    {
        var department = AddDepartment("D5");
        var employee = AddEmployee("u-bank-1", department);
        var period = AddPeriod(2026, 10);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var result = await _queries.GetBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = period.Id });

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data!.EmployeesCount);
        Assert.Equal(800m, result.Data.TotalTransferAmount);
        var row = Assert.Single(result.Data.Employees);
        Assert.Equal(employee.Id, row.EmployeeId);
        Assert.Equal(800m, row.Amount);
    }

    private PayrollAdjustment AddAdjustment(
        Employee employee,
        PayrollPeriod period,
        string title,
        decimal amount)
    {
        var adjustment = new PayrollAdjustment
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Type = AdjustmentType.Bonus,
            Title = title,
            Amount = amount,
            IsApplied = false,
        };

        _context.PayrollAdjustments.Add(adjustment);
        _context.SaveChanges();

        return adjustment;
    }
}
