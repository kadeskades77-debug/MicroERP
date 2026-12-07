using AutoMapper;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// Phase 2 (Employee Payroll History): the report returns a { Items, Totals }
/// wrapper. Totals are the SUM of the persisted Payroll columns over the
/// returned rows (never recalculated), PeriodName follows the PayrollProfile
/// "{Month}/{Year}" convention, and position names use the paired-name
/// convention (both languages returned, the client selects). Uses the
/// established EF InMemory test infrastructure; no application database is
/// touched.
/// </summary>
public sealed class EmployeePayrollHistoryReportQueriesTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;

    public EmployeePayrollHistoryReportQueriesTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"employee-payroll-history-{Guid.NewGuid()}")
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

    private Position AddPosition(string code)
    {
        var position = new Position
        {
            Code = code,
            NameAr = $"{code}-ar",
            NameEn = $"{code}-en",
        };

        _context.Positions.Add(position);
        _context.SaveChanges();

        return position;
    }

    private Employee AddEmployee(
        string userId,
        Department department,
        Position? position = null)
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
            PositionId = position?.Id,
            Position = position,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private PayrollPeriod AddPeriod(
        int year,
        int month)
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
        decimal grossSalary,
        decimal totalAllowances,
        decimal totalOvertime,
        decimal totalDeductions,
        decimal netSalary)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Status = PayrollStatus.Draft,
            GrossSalary = grossSalary,
            TotalAllowances = totalAllowances,
            TotalOvertime = totalOvertime,
            TotalDeductions = totalDeductions,
            NetSalary = netSalary,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private static EmployeePayrollHistoryFilterDto FilterFor(
        int employeeId)
        => new() { EmployeeId = employeeId };

    // =========================================================
    // Wrapper contract + totals
    // =========================================================

    [Fact]
    public async Task WrapperContract_ReturnsItemsAndTotals()
    {
        var department = AddDepartment("D1");
        var employee = AddEmployee("emp-wrapper", department);
        var period = AddPeriod(2026, 1);
        AddPayroll(employee, period, 1000m, 100m, 50m, 80m, 1070m);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data.Items);
        Assert.NotNull(result.Data.Totals);

        var item = Assert.Single(result.Data.Items);
        Assert.Equal(employee.Id, item.EmployeeId);
        Assert.Equal(1000m, item.GrossSalary);
        Assert.Equal(1070m, item.NetSalary);
    }

    [Fact]
    public async Task Totals_AreSumsOfPersistedRowValues()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("emp-totals", department);

        AddPayroll(
            employee,
            AddPeriod(2026, 3),
            1000m,
            100m,
            50m,
            80m,
            1070m);
        AddPayroll(
            employee,
            AddPeriod(2026, 2),
            2000m,
            200m,
            0m,
            160m,
            2040m);
        AddPayroll(
            employee,
            AddPeriod(2026, 1),
            1500m,
            0m,
            25m,
            40m,
            1485m);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        var data = result.Data!;

        // Wrapper totals equal the sum of the returned rows...
        Assert.Equal(
            data.Items.Sum(x => x.GrossSalary),
            data.Totals.GrossSalary);
        Assert.Equal(
            data.Items.Sum(x => x.TotalAllowances),
            data.Totals.TotalAllowances);
        Assert.Equal(
            data.Items.Sum(x => x.TotalOvertime),
            data.Totals.TotalOvertime);
        Assert.Equal(
            data.Items.Sum(x => x.TotalDeductions),
            data.Totals.TotalDeductions);
        Assert.Equal(
            data.Items.Sum(x => x.NetSalary),
            data.Totals.NetSalary);

        // ...and equal a fresh SUM over the persisted Payroll columns
        // (persisted values, never recalculated).
        var persisted = await _context.Payrolls
            .AsNoTracking()
            .Where(x => x.EmployeeId == employee.Id)
            .ToListAsync();

        Assert.Equal(
            persisted.Sum(x => x.GrossSalary),
            data.Totals.GrossSalary);
        Assert.Equal(
            persisted.Sum(x => x.TotalAllowances),
            data.Totals.TotalAllowances);
        Assert.Equal(
            persisted.Sum(x => x.TotalOvertime),
            data.Totals.TotalOvertime);
        Assert.Equal(
            persisted.Sum(x => x.TotalDeductions),
            data.Totals.TotalDeductions);
        Assert.Equal(
            persisted.Sum(x => x.NetSalary),
            data.Totals.NetSalary);

        // Explicit expected values (4500 / 300 / 75 / 280 / 4595).
        Assert.Equal(4500m, data.Totals.GrossSalary);
        Assert.Equal(300m, data.Totals.TotalAllowances);
        Assert.Equal(75m, data.Totals.TotalOvertime);
        Assert.Equal(280m, data.Totals.TotalDeductions);
        Assert.Equal(4595m, data.Totals.NetSalary);
    }

    [Fact]
    public async Task Totals_Zero_WhenEmployeeHasNoPayrolls()
    {
        var department = AddDepartment("D3");
        var employee = AddEmployee("emp-empty", department);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        var data = result.Data!;
        Assert.Empty(data.Items);
        Assert.Equal(0m, data.Totals.GrossSalary);
        Assert.Equal(0m, data.Totals.TotalAllowances);
        Assert.Equal(0m, data.Totals.TotalOvertime);
        Assert.Equal(0m, data.Totals.TotalDeductions);
        Assert.Equal(0m, data.Totals.NetSalary);
    }

    [Fact]
    public async Task UnknownEmployee_ReturnsFailure()
    {
        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(-999));

        Assert.False(result.Success);
        Assert.Null(result.Data);
    }

    // =========================================================
    // Ordering + period name
    // =========================================================

    [Fact]
    public async Task Items_OrderedYearMonthDescending_PeriodNameComposed()
    {
        var department = AddDepartment("D4");
        var employee = AddEmployee("emp-order", department);

        var period2026Mar = AddPeriod(2026, 3);
        var period2026Jan = AddPeriod(2026, 1);
        var period2025Dec = AddPeriod(2025, 12);

        AddPayroll(employee, period2025Dec, 1m, 0m, 0m, 0m, 1m);
        AddPayroll(employee, period2026Jan, 1m, 0m, 0m, 0m, 1m);
        AddPayroll(employee, period2026Mar, 1m, 0m, 0m, 0m, 1m);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        var items = result.Data!.Items;

        Assert.Equal(3, items.Count);
        Assert.Equal(
            new[] { period2026Mar.Id, period2026Jan.Id, period2025Dec.Id },
            items.Select(x => x.PayrollPeriodId).ToArray());

        // PeriodName follows the PayrollProfile "{Month}/{Year}" convention.
        Assert.Equal("3/2026", items[0].PeriodName);
        Assert.Equal("1/2026", items[1].PeriodName);
        Assert.Equal("12/2025", items[2].PeriodName);

        Assert.Equal(2026, items[0].Year);
        Assert.Equal(3, items[0].Month);
        Assert.Equal(period2026Mar.Id, items[0].PayrollPeriodId);
        Assert.True(items[0].PayrollId > 0);
    }

    // =========================================================
    // Position localization (paired names, null-safe)
    // =========================================================

    [Fact]
    public async Task PositionNames_Paired_WhenPositionAssigned()
    {
        var department = AddDepartment("D5");
        var position = AddPosition("ENG");
        var employee = AddEmployee(
            "emp-with-position",
            department,
            position);

        AddPayroll(
            employee,
            AddPeriod(2026, 1),
            1000m,
            0m,
            0m,
            0m,
            1000m);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        var item = Assert.Single(result.Data!.Items);
        Assert.Equal("ENG-ar", item.PositionNameAr);
        Assert.Equal("ENG-en", item.PositionNameEn);
        Assert.Equal("D5", item.Department);
        Assert.Equal("emp-with-position", item.EmployeeName);
    }

    [Fact]
    public async Task PositionNames_Null_WhenNoPositionAssigned()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("emp-no-position", department);

        AddPayroll(
            employee,
            AddPeriod(2026, 1),
            1000m,
            0m,
            0m,
            0m,
            1000m);

        var result = await _queries.GetEmployeePayrollHistoryAsync(
            FilterFor(employee.Id));

        Assert.True(result.Success);
        var item = Assert.Single(result.Data!.Items);
        Assert.Null(item.PositionNameAr);
        Assert.Null(item.PositionNameEn);
    }

    // =========================================================
    // Export call sites still compile/work against the wrapper
    // =========================================================

    [Fact]
    public async Task Exports_ConsumeWrapperItems_AndProduceBytes()
    {
        var department = AddDepartment("D7");
        var employee = AddEmployee("emp-export", department);

        AddPayroll(
            employee,
            AddPeriod(2026, 2),
            1000m,
            100m,
            50m,
            80m,
            1070m);
        AddPayroll(
            employee,
            AddPeriod(2026, 1),
            2000m,
            0m,
            0m,
            160m,
            1840m);

        var filter = FilterFor(employee.Id);

        var excelService = new PayrollExcelExportService(
            _queries,
            new ExcelExportService(),
            new PayrollQueries(_context, null!));

        var excelBytes = await excelService.ExportEmployeePayrollHistoryAsync(
            filter);
        Assert.NotNull(excelBytes);
        Assert.NotEmpty(excelBytes);

        var pdfService = new EmployeePayrollHistoryPdfService(_queries);
        var pdfBytes = await pdfService.GenerateAsync(filter);
        Assert.NotNull(pdfBytes);
        Assert.NotEmpty(pdfBytes);
    }

    // =========================================================
    // Relational SQL translation (inspection only, no connection)
    // =========================================================

    [Fact]
    public void HistoryProjection_TranslatesToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to translate the
        // expression tree; no connection to any database is opened. This
        // guards the production projection shape (nullable Position ternary +
        // interpolated PeriodName) against EF translation errors that the
        // InMemory provider cannot detect.
        var sqlServerOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;" +
                "Database=unused_translation_check;" +
                "Trusted_Connection=True;TrustServerCertificate=True;")
            .Options;

        using var relationalContext = new ApplicationDbContext(sqlServerOptions);

        var query = relationalContext.Payrolls
            .AsNoTracking()
            .Where(x => x.EmployeeId == 1)
            .Select(x => new
            {
                PositionNameAr = x.Employee.Position != null
                    ? x.Employee.Position.NameAr
                    : null,
                PositionNameEn = x.Employee.Position != null
                    ? x.Employee.Position.NameEn
                    : null,
                PeriodName =
                    $"{x.PayrollPeriod.Month}/{x.PayrollPeriod.Year}",
            });

        var sql = query.ToQueryString();

        // Nullable Position ternary translates to a LEFT JOIN (row survives
        // with NULL names when no position is assigned)...
        Assert.Contains("LEFT JOIN", sql, StringComparison.OrdinalIgnoreCase);

        // ...and the interpolated PeriodName is composed from the persisted
        // period columns in the top-level projection (Month/Year selected
        // server-side, string built client-side - allowed top-level only).
        Assert.Contains("[Month]", sql, StringComparison.Ordinal);
        Assert.Contains("[Year]", sql, StringComparison.Ordinal);
    }
}
