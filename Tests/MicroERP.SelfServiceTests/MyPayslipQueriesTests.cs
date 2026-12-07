using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class MyPayslipQueriesTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollQueries _queries;

    public MyPayslipQueriesTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-payslip-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
        _queries = new PayrollQueries(_context, null!);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Employee AddEmployee(string userId, string fullName)
    {
        var department = new Department
        {
            Code = "ENG",
            NameAr = "Engineering",
            NameEn = "Engineering",
        };

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = fullName,
            FullName = fullName,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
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
            EndDate = new DateOnly(year, month, 28),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        PayrollStatus status,
        string? bankAccountNumber = null,
        string? iban = null)
    {
        var payroll = new Payroll
        {
            Employee = employee,
            PayrollPeriod = period,
            GrossSalary = 10000m,
            NetSalary = 8000m,
            Status = status,
            PaidOn = status == PayrollStatus.Paid
                ? new DateTime(2026, 2, 1)
                : null,
            BankName = "Test Bank",
            BankAccountNumber = bankAccountNumber,
            IBAN = iban,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    [Fact]
    public async Task GetMyPayslip_OwnPaidPayroll_ReturnsMaskedBankDetails()
    {
        var employee = AddEmployee("user-a", "Employee A");
        var period = AddPeriod(2026, 2);

        const string rawAccount = "1234567890123456";
        const string rawIban = "SA0312345678901234567890";

        var payroll = AddPayroll(
            employee,
            period,
            PayrollStatus.Paid,
            rawAccount,
            rawIban);

        var result = await _queries.GetMyPayslipAsync(
            employee.Id,
            payroll.Id,
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotEqual(rawAccount, result.BankAccountNumber);
        Assert.NotEqual(rawIban, result.IBAN);
        Assert.Equal("************3456", result.BankAccountNumber);
        Assert.StartsWith("*", result.IBAN);
        Assert.EndsWith("7890", result.IBAN);
        Assert.Equal("Test Bank", result.BankName);
        Assert.Equal(PayrollStatus.Paid, result.Status);
    }

    [Fact]
    public async Task GetMyPayslip_AnotherEmployeesPaidPayroll_ReturnsNull()
    {
        var employeeA = AddEmployee("user-a", "Employee A");
        var employeeB = AddEmployee("user-b", "Employee B");
        var period = AddPeriod(2026, 2);

        var payrollB = AddPayroll(
            employeeB,
            period,
            PayrollStatus.Paid,
            "9999888877776666",
            "SA0399998888777766665555");

        var result = await _queries.GetMyPayslipAsync(
            employeeA.Id,
            payrollB.Id,
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetMyPayslip_OwnUnpaidPayroll_ReturnsNull()
    {
        var employee = AddEmployee("user-a", "Employee A");
        var period = AddPeriod(2026, 3);

        var payroll = AddPayroll(
            employee,
            period,
            PayrollStatus.Draft);

        var result = await _queries.GetMyPayslipAsync(
            employee.Id,
            payroll.Id,
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetMyPayslip_NonexistentPayroll_ReturnsNull()
    {
        var employee = AddEmployee("user-a", "Employee A");

        var result = await _queries.GetMyPayslipAsync(
            employee.Id,
            424242,
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetMyPayslips_ReturnsOnlyOwnPaidPayrolls_OrderedNewestFirst()
    {
        var employeeA = AddEmployee("user-a", "Employee A");
        var employeeB = AddEmployee("user-b", "Employee B");

        var jan = AddPeriod(2026, 1);
        var feb = AddPeriod(2026, 2);
        var mar = AddPeriod(2026, 3);

        var aJan = AddPayroll(employeeA, jan, PayrollStatus.Paid);
        var aFeb = AddPayroll(employeeA, feb, PayrollStatus.Paid);
        AddPayroll(employeeA, mar, PayrollStatus.Draft);
        AddPayroll(employeeB, feb, PayrollStatus.Paid);

        var result = await _queries.GetMyPayslipsAsync(
            employeeA.Id,
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(aFeb.Id, result[0].PayrollId);
        Assert.Equal(aJan.Id, result[1].PayrollId);
        Assert.All(result, item =>
            Assert.Equal(PayrollStatus.Paid, item.Status));
    }

    [Fact]
    public async Task GetMyPayslip_OwnPaidPayroll_WithoutBankDetails_ReturnsNullBankFields()
    {
        var employee = AddEmployee("user-a", "Employee A");
        var period = AddPeriod(2026, 2);

        var payroll = AddPayroll(employee, period, PayrollStatus.Paid);

        var result = await _queries.GetMyPayslipAsync(
            employee.Id,
            payroll.Id,
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result.BankAccountNumber);
        Assert.Null(result.IBAN);
    }
}
