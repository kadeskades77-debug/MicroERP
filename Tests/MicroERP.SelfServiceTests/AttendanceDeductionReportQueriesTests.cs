using AutoMapper;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Entities.EmployeeAttendance;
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
/// Phase 1 (Attendance Deductions): the report's authoritative row source is
/// persisted PayrollItems with Source = Attendance (Type = Deduction,
/// Amount > 0). Attendance records only enrich minute/day columns and never
/// determine row inclusion. Persisted amounts are summed, never recalculated.
/// Uses the established EF InMemory test infrastructure; no application
/// database is touched.
/// </summary>
public sealed class AttendanceDeductionReportQueriesTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;

    public AttendanceDeductionReportQueriesTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"attendance-deduction-report-{Guid.NewGuid()}")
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

    private Employee AddEmployee(
        string userId,
        Department department)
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
        PayrollPeriod period)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Status = PayrollStatus.Draft,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private PayrollItem AddPayrollItem(
        Payroll payroll,
        string itemName,
        SalaryComponentType type,
        decimal amount,
        PayrollItemSource source)
    {
        var item = new PayrollItem
        {
            PayrollId = payroll.Id,
            Payroll = payroll,
            ItemName = itemName,
            Type = type,
            Amount = amount,
            Source = source,
        };

        _context.PayrollItems.Add(item);
        _context.SaveChanges();

        return item;
    }

    private AttendanceRecord AddAttendanceRecord(
        Employee employee,
        DateOnly date,
        AttendanceStatus status,
        int lateMinutes = 0,
        int earlyLeaveMinutes = 0,
        int lostTimeMinutes = 0)
    {
        var record = new AttendanceRecord
        {
            EmployeeId = employee.Id,
            Employee = employee,
            Date = date,
            Status = status,
            LateMinutes = lateMinutes,
            EarlyLeaveMinutes = earlyLeaveMinutes,
            LostTimeMinutes = lostTimeMinutes,
            WorkedMinutes = 480,
            ExpectedMinutes = 480,
        };

        _context.AttendanceRecords.Add(record);
        _context.SaveChanges();

        return record;
    }

    private AttendanceDeductionReportFilterDto FilterFor(
        PayrollPeriod period,
        int? departmentId = null,
        int? employeeId = null)
        => new()
        {
            PayrollPeriodId = period.Id,
            DepartmentId = departmentId,
            EmployeeId = employeeId,
        };

    // =========================================================
    // Inclusion / exclusion semantics
    // =========================================================

    [Fact]
    public async Task IncludesEmployee_WithAttendanceDeductionItem()
    {
        var department = AddDepartment("D1");
        var employee = AddEmployee("emp-include", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "ABSENT",
            SalaryComponentType.Deduction,
            150m,
            PayrollItemSource.Attendance);

        AddAttendanceRecord(
            employee,
            new DateOnly(2026, 1, 5),
            AttendanceStatus.Absent);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(employee.Id, row.EmployeeId);
        Assert.Equal("emp-include", row.EmployeeName);
        Assert.Equal("D1", row.Department);
        Assert.Equal(150m, row.DeductionAmount);
        Assert.Equal(1, row.AbsentDays);
    }

    [Fact]
    public async Task ExcludesEmployee_WithOnlyAttendanceRecords_NoPayrollItems()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("emp-records-only", department);
        var period = AddPeriod(2026, 1);

        AddAttendanceRecord(
            employee,
            new DateOnly(2026, 1, 6),
            AttendanceStatus.Absent);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task ExcludesEmployee_WithOnlyNonAttendanceItems()
    {
        var department = AddDepartment("D3");
        var employee = AddEmployee("emp-salary-only", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "ALLOWANCE",
            SalaryComponentType.Allowance,
            500m,
            PayrollItemSource.SalaryComponent);

        AddPayrollItem(
            payroll,
            "OVERTIME",
            SalaryComponentType.Allowance,
            200m,
            PayrollItemSource.Overtime);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task ExcludesEmployee_WithOnlyZeroAmountAttendanceItems()
    {
        var department = AddDepartment("D4");
        var employee = AddEmployee("emp-zero", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "LOST_TIME",
            SalaryComponentType.Deduction,
            0m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task ExcludesEmployee_WithAttendanceSourceButNonDeductionType()
    {
        var department = AddDepartment("D5");
        var employee = AddEmployee("emp-wrong-type", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "ATTENDANCE-ALLOWANCE",
            SalaryComponentType.Allowance,
            100m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    // =========================================================
    // Deduplication & persisted amounts
    // =========================================================

    [Fact]
    public async Task MultipleAttendanceItems_ProduceSingleRow_WithSummedPersistedAmounts()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("emp-multi", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "ABSENT",
            SalaryComponentType.Deduction,
            60.50m,
            PayrollItemSource.Attendance);

        AddPayrollItem(
            payroll,
            "PARTIAL_ATTENDANCE",
            SalaryComponentType.Deduction,
            39.50m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(employee.Id, row.EmployeeId);
        Assert.Equal(100.00m, row.DeductionAmount);
    }

    [Fact]
    public async Task PersistsExactAmounts_WithoutRecalculation()
    {
        var department = AddDepartment("D7");
        var employee = AddEmployee("emp-exact", department);
        var period = AddPeriod(2026, 1);
        var payroll = AddPayroll(employee, period);

        AddPayrollItem(
            payroll,
            "LOST_TIME",
            SalaryComponentType.Deduction,
            123.45m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(123.45m, row.DeductionAmount);

        // The persisted item is untouched by the report query.
        var persisted = Assert.Single(
            _context.PayrollItems.AsNoTracking().ToList());
        Assert.Equal(123.45m, persisted.Amount);
    }

    // =========================================================
    // Period semantics
    // =========================================================

    [Fact]
    public async Task FiltersByPeriod_OnlySelectedPeriodItemsCount()
    {
        var department = AddDepartment("D8");
        var employee = AddEmployee("emp-periods", department);
        var selected = AddPeriod(2026, 1);
        var other = AddPeriod(2026, 2);

        AddPayrollItem(
            AddPayroll(employee, selected),
            "ABSENT",
            SalaryComponentType.Deduction,
            100m,
            PayrollItemSource.Attendance);

        AddPayrollItem(
            AddPayroll(employee, other),
            "ABSENT",
            SalaryComponentType.Deduction,
            999m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(selected));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(100m, row.DeductionAmount);
    }

    [Fact]
    public async Task ExcludesEmployeeWhoseItemsBelongToAnotherPeriodOnly()
    {
        var department = AddDepartment("D9");
        var employee = AddEmployee("emp-other-period", department);
        var selected = AddPeriod(2026, 1);
        var other = AddPeriod(2026, 2);

        AddPayrollItem(
            AddPayroll(employee, other),
            "ABSENT",
            SalaryComponentType.Deduction,
            100m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(selected));

        Assert.True(result.Success);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task ReturnsFailure_WhenPeriodNotFound()
    {
        var result = await _queries.GetAttendanceDeductionReportAsync(
            new AttendanceDeductionReportFilterDto
            {
                PayrollPeriodId = int.MaxValue,
            });

        Assert.False(result.Success);
    }

    // =========================================================
    // Employee & department filters
    // =========================================================

    [Fact]
    public async Task FiltersByEmployeeId()
    {
        var department = AddDepartment("D10");
        var employeeA = AddEmployee("emp-a", department);
        var employeeB = AddEmployee("emp-b", department);
        var period = AddPeriod(2026, 1);

        AddPayrollItem(
            AddPayroll(employeeA, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            100m,
            PayrollItemSource.Attendance);

        AddPayrollItem(
            AddPayroll(employeeB, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            200m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period, employeeId: employeeA.Id));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(employeeA.Id, row.EmployeeId);
        Assert.Equal(100m, row.DeductionAmount);
    }

    [Fact]
    public async Task FiltersByDepartmentId()
    {
        var departmentA = AddDepartment("DEPT-A");
        var departmentB = AddDepartment("DEPT-B");
        var employeeA = AddEmployee("emp-dept-a", departmentA);
        var employeeB = AddEmployee("emp-dept-b", departmentB);
        var period = AddPeriod(2026, 1);

        AddPayrollItem(
            AddPayroll(employeeA, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            100m,
            PayrollItemSource.Attendance);

        AddPayrollItem(
            AddPayroll(employeeB, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            200m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period, departmentId: departmentA.Id));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(employeeA.Id, row.EmployeeId);
    }

    // =========================================================
    // Minutes enrichment (non-authoritative)
    // =========================================================

    [Fact]
    public async Task EnrichesMinutes_FromInPeriodAttendanceRecordsOnly()
    {
        var department = AddDepartment("D11");
        var employee = AddEmployee("emp-minutes", department);
        var period = AddPeriod(2026, 1);

        AddPayrollItem(
            AddPayroll(employee, period),
            "PARTIAL_ATTENDANCE",
            SalaryComponentType.Deduction,
            50m,
            PayrollItemSource.Attendance);

        AddAttendanceRecord(
            employee,
            new DateOnly(2026, 1, 5),
            AttendanceStatus.PartialAttendance,
            lateMinutes: 10,
            earlyLeaveMinutes: 5,
            lostTimeMinutes: 3);

        // Outside the selected period: must not contribute minutes.
        AddAttendanceRecord(
            employee,
            new DateOnly(2026, 2, 5),
            AttendanceStatus.PartialAttendance,
            lateMinutes: 99,
            earlyLeaveMinutes: 99,
            lostTimeMinutes: 99);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(10, row.LateMinutes);
        Assert.Equal(5, row.EarlyLeaveMinutes);
        Assert.Equal(3, row.LostTimeMinutes);
        Assert.Equal(50m, row.DeductionAmount);
    }

    [Fact]
    public async Task IncludesEmployee_WithItemsButNoAttendanceRecords_WithZeroMinutes()
    {
        var department = AddDepartment("D12");
        var employee = AddEmployee("emp-no-records", department);
        var period = AddPeriod(2026, 1);

        AddPayrollItem(
            AddPayroll(employee, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            75m,
            PayrollItemSource.Attendance);

        var result = await _queries.GetAttendanceDeductionReportAsync(
            FilterFor(period));

        Assert.True(result.Success);
        var row = Assert.Single(result.Data!);
        Assert.Equal(75m, row.DeductionAmount);
        Assert.Equal(0, row.AbsentDays);
        Assert.Equal(0, row.LateMinutes);
        Assert.Equal(0, row.EarlyLeaveMinutes);
        Assert.Equal(0, row.LostTimeMinutes);
    }

    // =========================================================
    // List / export consistency
    // =========================================================

    [Fact]
    public async Task ExcelAndPdfExports_ConsumeSameQuery_AndProduceOutput()
    {
        var department = AddDepartment("D13");
        var employee = AddEmployee("emp-exports", department);
        var period = AddPeriod(2026, 1);

        AddPayrollItem(
            AddPayroll(employee, period),
            "ABSENT",
            SalaryComponentType.Deduction,
            150m,
            PayrollItemSource.Attendance);

        var filter = FilterFor(period);

        var list = await _queries.GetAttendanceDeductionReportAsync(filter);
        Assert.True(list.Success);
        var row = Assert.Single(list.Data!);
        Assert.Equal(150m, row.DeductionAmount);

        var excelService = new PayrollExcelExportService(
            _queries,
            new ExcelExportService(),
            new PayrollQueries(_context, null!));

        var excelBytes = await excelService.ExportAttendanceDeductionReportAsync(
            filter);
        Assert.NotNull(excelBytes);
        Assert.NotEmpty(excelBytes);

        var pdfService = new AttendanceDeductionPdfService(_queries);
        var pdfBytes = await pdfService.GenerateAsync(filter);
        Assert.NotNull(pdfBytes);
        Assert.NotEmpty(pdfBytes);
    }

    // =========================================================
    // Relational SQL translation (inspection only, no connection)
    // =========================================================

    [Fact]
    public void DeductionRowQuery_TranslatesToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to translate the
        // expression tree; no connection to any database is opened. This
        // guards the production query shape (GroupBy over navigations with
        // Sum + EF global soft-delete filters) against EF translation errors
        // that the InMemory provider cannot detect.
        var sqlServerOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;" +
                "Database=unused_translation_check;" +
                "Trusted_Connection=True;TrustServerCertificate=True;")
            .Options;

        using var relationalContext = new ApplicationDbContext(sqlServerOptions);

        var query = relationalContext.PayrollItems
            .AsNoTracking()
            .Where(x =>
                x.Payroll.PayrollPeriodId == 1 &&
                x.Source == PayrollItemSource.Attendance &&
                x.Type == SalaryComponentType.Deduction &&
                x.Amount > 0)
            .GroupBy(x => new
            {
                x.Payroll.EmployeeId,
                EmployeeName = x.Payroll.Employee.User.FullName,
                Department = x.Payroll.Employee.Department.NameAr,
            })
            .Select(x => new
            {
                x.Key.EmployeeId,
                x.Key.EmployeeName,
                x.Key.Department,
                DeductionAmount = x.Sum(i => i.Amount),
            });

        var sql = query.ToQueryString();

        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);

        // One output row per employee: grouping is by EmployeeId, so joins
        // over PayrollItems cannot multiply employee rows or inflate amounts.
        Assert.Contains("[e].[Id]", sql, StringComparison.Ordinal);
    }
}
