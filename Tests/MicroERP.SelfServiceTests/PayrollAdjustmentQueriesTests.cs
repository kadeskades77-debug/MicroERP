using AutoMapper;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class PayrollAdjustmentQueriesTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly IMapper _mapper;
    private readonly PayrollAdjustmentQueries _queries;

    public PayrollAdjustmentQueriesTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-adjquery-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollAdjustmentProfile>())
            .CreateMapper();

        _queries = new PayrollAdjustmentQueries(_context, _mapper);
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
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

    private PayrollAdjustment AddAdjustment(
        Employee employee,
        PayrollPeriod period,
        string title,
        AdjustmentType type = AdjustmentType.Bonus)
    {
        var adjustment = new PayrollAdjustment
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Type = type,
            Title = title,
            Amount = 100m,
            IsApplied = false,
        };

        _context.PayrollAdjustments.Add(adjustment);
        _context.SaveChanges();

        return adjustment;
    }

    private static PagedRequest Page(int pageNumber = 1, int pageSize = 10) =>
        new() { PageNumber = pageNumber, PageSize = pageSize };

    private static PayrollAdjustmentFilterDto NoFilters() => new();


    // =========================================================
    // No-filter behavior (unchanged baseline)
    // =========================================================

    [Fact]
    public async Task GetAllAsync_NoFilters_ReturnsAllAdjustments()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Bonus One");
        AddAdjustment(employee, period, "Deduction Two", AdjustmentType.Deduction);

        var result = await _queries.GetAllAsync(NoFilters(), Page(), default);

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.TotalCount);
        Assert.Equal(2, result.Data.Items.Count);
    }


    // =========================================================
    // Individual filters
    // =========================================================

    [Fact]
    public async Task GetAllAsync_TypeFilter_ReturnsOnlyMatchingType()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Bonus One");
        AddAdjustment(employee, period, "Deduction One", AdjustmentType.Deduction);

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Type = AdjustmentType.Bonus },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Bonus One", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_PayrollPeriodFilter_ReturnsOnlyThatPeriod()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var january = AddPeriod(2026, 1);
        var february = AddPeriod(2026, 2);

        AddAdjustment(employee, january, "January Bonus");
        AddAdjustment(employee, february, "February Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { PayrollPeriodId = january.Id },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("January Bonus", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_DepartmentFilter_ReturnsAdjustmentsOfEmployeesInDepartment()
    {
        var engineering = AddDepartment("ENG");
        var sales = AddDepartment("SALES");
        var engEmployee = AddEmployee("emp-eng", engineering);
        var salesEmployee = AddEmployee("emp-sales", sales);
        var period = AddPeriod(2026, 1);

        AddAdjustment(engEmployee, period, "Eng Bonus");
        AddAdjustment(salesEmployee, period, "Sales Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { DepartmentId = engineering.Id },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Eng Bonus", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_EmployeeFilter_ReturnsOnlyThatEmployee()
    {
        var dept = AddDepartment("ENG");
        var employeeA = AddEmployee("emp-a", dept);
        var employeeB = AddEmployee("emp-b", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employeeA, period, "A Bonus");
        AddAdjustment(employeeB, period, "B Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { EmployeeId = employeeA.Id },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("A Bonus", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_Search_MatchesTitleCaseInsensitively()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Ramadan Bonus");
        AddAdjustment(employee, period, "Overtime Pay");
        AddAdjustment(employee, period, "ramadan allowance");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "RAMADAN" },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.TotalCount);
        Assert.All(
            result.Data.Items,
            item => Assert.Contains("ramadan", item.Title.ToLower()));
    }

    [Fact]
    public async Task GetAllAsync_Search_TrimsSurroundingWhitespace()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Holiday Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "  Holiday  " },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Holiday Bonus", Assert.Single(result.Data.Items).Title);
    }


    // =========================================================
    // Null / empty / whitespace filter values
    // =========================================================

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAllAsync_SearchNullOrEmpty_IgnoresSearchFilter(
        string? search)
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Bonus One");
        AddAdjustment(employee, period, "Bonus Two");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = search },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.TotalCount);
    }

    [Fact]
    public async Task GetAllAsync_OptionalFiltersNull_ReturnsAllAdjustments()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Bonus One");
        AddAdjustment(employee, period, "Deduction One", AdjustmentType.Deduction);

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                EmployeeId = null,
                PayrollPeriodId = null,
                DepartmentId = null,
                Type = null,
                IsApplied = null,
                Search = null,
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.TotalCount);
    }


    // =========================================================
    // Combined filters
    // =========================================================

    [Fact]
    public async Task GetAllAsync_CombinedFilters_AllCriteriaMustMatch()
    {
        var engineering = AddDepartment("ENG");
        var sales = AddDepartment("SALES");
        var engEmployee = AddEmployee("emp-eng", engineering);
        var salesEmployee = AddEmployee("emp-sales", sales);
        var january = AddPeriod(2026, 1);
        var february = AddPeriod(2026, 2);

        // Matches every criterion.
        AddAdjustment(engEmployee, january, "Ramadan Bonus");

        // Same department + period + type, different employee.
        AddAdjustment(AddEmployee("emp-eng-2", engineering), january, "Ramadan Bonus");

        // Same employee + period, wrong type.
        AddAdjustment(engEmployee, january, "Ramadan Bonus Fee", AdjustmentType.Deduction);

        // Same employee + type, wrong period.
        AddAdjustment(engEmployee, february, "Ramadan Bonus");

        // Same employee + period + type, name does not match.
        AddAdjustment(engEmployee, january, "Holiday Bonus");

        // Same period + type + name, wrong department.
        AddAdjustment(salesEmployee, january, "Ramadan Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                DepartmentId = engineering.Id,
                EmployeeId = engEmployee.Id,
                PayrollPeriodId = january.Id,
                Type = AdjustmentType.Bonus,
                Search = "ramadan",
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Ramadan Bonus", Assert.Single(result.Data.Items).Title);
    }


    // =========================================================
    // Pagination and filtered total count
    // =========================================================

    [Fact]
    public async Task GetAllAsync_FilteredResults_PaginatesAndCountsAfterFiltering()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        for (var i = 1; i <= 5; i++)
        {
            AddAdjustment(employee, period, $"Matching Bonus {i}");
        }

        AddAdjustment(employee, period, "Holiday Bonus");
        AddAdjustment(
            AddEmployee("emp-b", dept),
            period,
            "Other Employee Bonus");

        var page1 = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "matching" },
            Page(pageNumber: 1, pageSize: 2),
            default);

        Assert.True(page1.Success);
        Assert.Equal(5, page1.Data!.TotalCount);
        Assert.Equal(3, page1.Data.TotalPages);
        Assert.Equal(2, page1.Data.Items.Count);

        var page2 = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "matching" },
            Page(pageNumber: 2, pageSize: 2),
            default);

        Assert.True(page2.Success);
        Assert.Equal(5, page2.Data!.TotalCount);
        Assert.Equal(2, page2.Data.Items.Count);

        var page3 = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "matching" },
            Page(pageNumber: 3, pageSize: 2),
            default);

        Assert.True(page3.Success);
        Assert.Equal(5, page3.Data!.TotalCount);
        Assert.Single(page3.Data.Items);
    }

    [Fact]
    public async Task GetAllAsync_FilteredTotalCount_IsNotUnfilteredCount()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Target Bonus");
        AddAdjustment(employee, period, "Noise One");
        AddAdjustment(employee, period, "Noise Two");
        AddAdjustment(employee, period, "Noise Three");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Search = "target" },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.NotEqual(4, result.Data.TotalCount);
    }


    // =========================================================
    // Year and period status filters
    // =========================================================

    [Fact]
    public async Task GetAllAsync_YearFilter_ReturnsOnlyThatYear()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period2025 = AddPeriod(2025, 12);
        var period2026 = AddPeriod(2026, 1);
        var period2026b = AddPeriod(2026, 2);

        AddAdjustment(employee, period2025, "Old Year Bonus");
        AddAdjustment(employee, period2026, "New Year Bonus");
        AddAdjustment(employee, period2026b, "New Year Bonus Two");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Year = 2026 },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.TotalCount);
        Assert.All(
            result.Data.Items,
            item => Assert.Contains("New Year", item.Title));
    }

    [Fact]
    public async Task GetAllAsync_PeriodStatusFilter_ReturnsOnlyMatchingStatus()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var openPeriod = AddPeriod(2026, 1, PayrollPeriodStatus.Open);
        var closedPeriod = AddPeriod(2026, 2, PayrollPeriodStatus.Closed);

        AddAdjustment(employee, openPeriod, "Open Period Bonus");
        AddAdjustment(employee, closedPeriod, "Closed Period Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                PeriodStatus = PayrollPeriodStatus.Closed,
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal(
            "Closed Period Bonus",
            Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_YearAndPeriodStatusFilter_Combined()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var closed2025 = AddPeriod(2025, 12, PayrollPeriodStatus.Closed);
        var open2026 = AddPeriod(2026, 1, PayrollPeriodStatus.Open);
        var closed2026 = AddPeriod(2026, 2, PayrollPeriodStatus.Closed);

        AddAdjustment(employee, closed2025, "Closed 2025");
        AddAdjustment(employee, open2026, "Open 2026");
        AddAdjustment(employee, closed2026, "Closed 2026");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                Year = 2026,
                PeriodStatus = PayrollPeriodStatus.Closed,
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Closed 2026", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_NonexistentYear_ReturnsEmptyResults()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        AddAdjustment(employee, period, "Existing Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Year = 1999 },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(0, result.Data!.TotalCount);
        Assert.Empty(result.Data.Items);
    }

    [Fact]
    public async Task GetAllAsync_CombinedFilters_IncludeYearAndStatus()
    {
        var engineering = AddDepartment("ENG");
        var sales = AddDepartment("SALES");
        var engEmployee = AddEmployee("emp-eng", engineering);
        var salesEmployee = AddEmployee("emp-sales", engineering);
        var closed2026 = AddPeriod(2026, 2, PayrollPeriodStatus.Closed);
        var open2026 = AddPeriod(2026, 1, PayrollPeriodStatus.Open);
        var closed2025 = AddPeriod(2025, 12, PayrollPeriodStatus.Closed);
        var closedSales2026 = AddPeriod(2026, 3, PayrollPeriodStatus.Closed);

        AddAdjustment(engEmployee, closed2026, "Ramadan Bonus");
        AddAdjustment(engEmployee, open2026, "Ramadan Bonus", AdjustmentType.Deduction);
        AddAdjustment(engEmployee, closed2025, "Ramadan Bonus");
        AddAdjustment(salesEmployee, closedSales2026, "Ramadan Bonus");

        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                DepartmentId = engineering.Id,
                EmployeeId = engEmployee.Id,
                Year = 2026,
                PeriodStatus = PayrollPeriodStatus.Closed,
                Type = AdjustmentType.Bonus,
                Search = "ramadan",
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("Ramadan Bonus", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_PayrollPeriodId_TakesPrecedenceOverYearAndStatus()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var open2025 = AddPeriod(2025, 6, PayrollPeriodStatus.Open);
        var closed2026 = AddPeriod(2026, 6, PayrollPeriodStatus.Closed);

        AddAdjustment(employee, open2025, "2025 Open Bonus");
        AddAdjustment(employee, closed2026, "2026 Closed Bonus");

        // Conflicting selectors: the period id points at 2025/Open while the
        // year/status selectors describe 2026/Closed. The period id wins.
        var result = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto
            {
                PayrollPeriodId = open2025.Id,
                Year = 2026,
                PeriodStatus = PayrollPeriodStatus.Closed,
            },
            Page(),
            default);

        Assert.True(result.Success);
        Assert.Equal(1, result.Data!.TotalCount);
        Assert.Equal("2025 Open Bonus", Assert.Single(result.Data.Items).Title);
    }

    [Fact]
    public async Task GetAllAsync_YearFilter_CountsBeforePagination()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period2026 = AddPeriod(2026, 1);
        var period2025 = AddPeriod(2025, 1);

        for (var i = 1; i <= 5; i++)
        {
            AddAdjustment(employee, period2026, $"Matching Bonus {i}");
        }

        AddAdjustment(employee, period2026, "Noise Bonus");
        AddAdjustment(employee, period2025, "Old Year Bonus");

        var page1 = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Year = 2026 },
            Page(pageNumber: 1, pageSize: 4),
            default);

        Assert.True(page1.Success);
        Assert.Equal(6, page1.Data!.TotalCount);
        Assert.Equal(2, page1.Data.TotalPages);
        Assert.Equal(4, page1.Data.Items.Count);

        var page2 = await _queries.GetAllAsync(
            new PayrollAdjustmentFilterDto { Year = 2026 },
            Page(pageNumber: 2, pageSize: 4),
            default);

        Assert.True(page2.Success);
        Assert.Equal(6, page2.Data!.TotalCount);
        Assert.Equal(2, page2.Data.Items.Count);
        Assert.All(
            page2.Data.Items,
            item => Assert.DoesNotContain("Old Year", item.Title));
    }


    // =========================================================
    // Ordering preserved (Id descending, existing behavior)
    // =========================================================

    [Fact]
    public async Task GetAllAsync_ReturnsItemsOrderedByDescendingId()
    {
        var dept = AddDepartment("ENG");
        var employee = AddEmployee("emp-a", dept);
        var period = AddPeriod(2026, 1);

        var first = AddAdjustment(employee, period, "First");
        var second = AddAdjustment(employee, period, "Second");
        var third = AddAdjustment(employee, period, "Third");

        var result = await _queries.GetAllAsync(NoFilters(), Page(), default);

        Assert.True(result.Success);
        var titles = result.Data!.Items.Select(x => x.Title).ToList();
        Assert.Equal(
            new[] { third.Title, second.Title, first.Title },
            titles);
    }
}
