using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClosedXML.Excel;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Features.Payrolls.DTOs;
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
/// Phase 3 (Salary Records): GetPagedAsync gains a Department filter
/// (sequential AND; count computed post-filter / pre-paging; PageSize and
/// PageNumber clamped), GetAllAsync returns the FULL filtered set (unpaged)
/// that both new exports consume, and PayrollListDto.Department maps to the
/// department NameEn. Uses the established EF InMemory test infrastructure;
/// no application database is touched.
/// </summary>
public sealed class SalaryRecordsQueryTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollQueries _queries;

    public SalaryRecordsQueryTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"salary-records-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollProfile>())
            .CreateMapper();

        _queries = new PayrollQueries(_context, mapper);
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
        PayrollPeriod period,
        PayrollStatus status,
        decimal gross,
        decimal allowances,
        decimal deductions,
        decimal net)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Status = status,
            GrossSalary = gross,
            TotalAllowances = allowances,
            TotalDeductions = deductions,
            NetSalary = net,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private static PayrollFilterDto FilterFor(
        int? departmentId = null,
        int? periodId = null,
        PayrollStatus? status = null,
        int pageNumber = 1,
        int pageSize = 20)
    {
        return new PayrollFilterDto
        {
            DepartmentId = departmentId,
            PeriodId = periodId,
            Status = status,
            PageNumber = pageNumber,
            PageSize = pageSize,
        };
    }

    // =========================================================
    // Department filter
    // =========================================================

    [Fact]
    public async Task DepartmentFilter_ReturnsOnlyThatDepartment()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var period = AddPeriod(2026, 1);

        var salesEmployee = AddEmployee("emp-sales", sales);
        var opsEmployee = AddEmployee("emp-ops", ops);

        AddPayroll(salesEmployee, period, PayrollStatus.Paid,
            5000m, 300m, 200m, 5100m);
        AddPayroll(opsEmployee, period, PayrollStatus.Paid,
            7000m, 400m, 300m, 7100m);

        var result = await _queries.GetPagedAsync(
            FilterFor(departmentId: sales.Id), default);

        Assert.True(result.Success);
        var item = Assert.Single(result.Data!.Items);
        Assert.Equal("emp-sales", item.EmployeeName);
        Assert.Equal("SALES", item.Department);
        Assert.Equal(1, result.Data.TotalCount);
    }

    [Fact]
    public async Task DepartmentFilter_CombinedWithStatusAndPeriod()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var jan = AddPeriod(2026, 1);
        var feb = AddPeriod(2026, 2);

        var salesEmployee = AddEmployee("emp-sales", sales);
        var opsEmployee = AddEmployee("emp-ops", ops);

        AddPayroll(salesEmployee, feb, PayrollStatus.Paid,
            5000m, 0m, 0m, 5000m);
        AddPayroll(salesEmployee, jan, PayrollStatus.Paid,
            4800m, 0m, 0m, 4800m);
        AddPayroll(salesEmployee, feb, PayrollStatus.Draft,
            5100m, 0m, 0m, 5100m);
        AddPayroll(opsEmployee, feb, PayrollStatus.Paid,
            7000m, 0m, 0m, 7000m);

        var result = await _queries.GetPagedAsync(FilterFor(
            departmentId: sales.Id,
            periodId: feb.Id,
            status: PayrollStatus.Paid), default);

        Assert.True(result.Success);
        var item = Assert.Single(result.Data!.Items);
        Assert.Equal("emp-sales", item.EmployeeName);
        Assert.Equal(feb.Id, item.PayrollPeriodId);
        Assert.Equal(PayrollStatus.Paid, item.Status);
        Assert.Equal(1, result.Data.TotalCount);
    }

    [Fact]
    public async Task TotalCount_ReflectsFilters_BeforePaging()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp", sales);
        var other = AddEmployee("emp-other", ops);

        AddPayroll(employee, period, PayrollStatus.Draft, 1000m, 0m, 0m, 1000m);
        AddPayroll(employee, period, PayrollStatus.Draft, 1100m, 0m, 0m, 1100m);
        AddPayroll(employee, period, PayrollStatus.Draft, 1200m, 0m, 0m, 1200m);
        AddPayroll(other, period, PayrollStatus.Draft, 9000m, 0m, 0m, 9000m);

        var result = await _queries.GetPagedAsync(
            FilterFor(departmentId: sales.Id, pageNumber: 1, pageSize: 2), default);

        Assert.True(result.Success);
        Assert.Equal(3, result.Data!.TotalCount);
        Assert.Equal(2, result.Data.Items.Count);
        Assert.Equal(2, result.Data.TotalPages);
    }

    [Fact]
    public async Task PageNumberAndPageSize_AreClamped()
    {
        var dept = AddDepartment("D1");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp", dept);

        AddPayroll(employee, period, PayrollStatus.Draft, 1000m, 0m, 0m, 1000m);
        AddPayroll(employee, period, PayrollStatus.Draft, 1100m, 0m, 0m, 1100m);

        var belowRange = await _queries.GetPagedAsync(
            FilterFor(pageNumber: 0, pageSize: 0), default);

        Assert.True(belowRange.Success);
        Assert.Equal(1, belowRange.Data!.PageNumber);
        Assert.Equal(1, belowRange.Data.PageSize);
        Assert.Single(belowRange.Data.Items);

        var aboveRange = await _queries.GetPagedAsync(
            FilterFor(pageNumber: 500, pageSize: 500), default);

        Assert.True(aboveRange.Success);
        Assert.Equal(100, aboveRange.Data!.PageSize);
        Assert.Equal(2, aboveRange.Data.TotalCount);
    }

    // =========================================================
    // Full filtered set (export source)
    // =========================================================

    [Fact]
    public async Task GetAllAsync_ReturnsFullFilteredSet_WhenPagedTruncates()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp", sales);
        var other = AddEmployee("emp-other", ops);

        AddPayroll(employee, period, PayrollStatus.Paid, 1000m, 0m, 0m, 1000m);
        AddPayroll(employee, period, PayrollStatus.Paid, 1100m, 0m, 0m, 1100m);
        AddPayroll(employee, period, PayrollStatus.Paid, 1200m, 0m, 0m, 1200m);
        AddPayroll(other, period, PayrollStatus.Paid, 9000m, 0m, 0m, 9000m);

        var paged = await _queries.GetPagedAsync(
            FilterFor(departmentId: sales.Id, pageNumber: 1, pageSize: 2), default);
        var all = await _queries.GetAllAsync(
            FilterFor(departmentId: sales.Id), default);

        Assert.True(paged.Success);
        Assert.True(all.Success);
        Assert.Equal(3, paged.Data!.TotalCount);
        Assert.Equal(2, paged.Data.Items.Count);
        Assert.Equal(3, all.Data!.Count);
        Assert.Equal(all.Data.Count, paged.Data.TotalCount);
    }

    [Fact]
    public async Task GetAllAsync_FiltersOutNonMatchingRows()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp", sales);
        var other = AddEmployee("emp-other", ops);

        AddPayroll(employee, period, PayrollStatus.Paid, 1000m, 0m, 0m, 1000m);
        AddPayroll(other, period, PayrollStatus.Paid, 9000m, 0m, 0m, 9000m);

        var all = await _queries.GetAllAsync(
            FilterFor(departmentId: sales.Id, status: PayrollStatus.Paid), default);
        var none = await _queries.GetAllAsync(
            FilterFor(departmentId: sales.Id, status: PayrollStatus.Approved), default);

        Assert.True(all.Success);
        var row = Assert.Single(all.Data!);
        Assert.Equal("emp", row.EmployeeName);
        Assert.Equal("SALES", row.Department);

        Assert.True(none.Success);
        Assert.Empty(none.Data!);
    }

    // =========================================================
    // Exports (Excel + PDF) consume the same full filtered set
    // =========================================================

    [Fact]
    public async Task ExcelExport_ParityWithPagedQuery_SameFilter()
    {
        var sales = AddDepartment("SALES");
        var ops = AddDepartment("OPS");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp-a", sales);
        var employeeB = AddEmployee("emp-b", sales);
        var other = AddEmployee("emp-other", ops);

        AddPayroll(employee, period, PayrollStatus.Paid, 5000m, 300m, 200m, 5100m);
        AddPayroll(employeeB, period, PayrollStatus.Paid, 4000m, 250m, 150m, 4100m);
        AddPayroll(other, period, PayrollStatus.Paid, 9000m, 0m, 0m, 9000m);

        var filter = FilterFor(departmentId: sales.Id, pageSize: 20);

        var paged = await _queries.GetPagedAsync(filter, default);
        Assert.True(paged.Success);
        Assert.Equal(2, paged.Data!.Items.Count);

        IMapper reportMapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        var excelService = new PayrollExcelExportService(
            new PayrollReportQueries(_context, reportMapper),
            new ExcelExportService(),
            _queries);

        var excelBytes = await excelService.ExportSalaryRecordsAsync(filter);
        Assert.NotNull(excelBytes);
        Assert.NotEmpty(excelBytes);

        using var stream = new MemoryStream(excelBytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();
        var lastRow = sheet.LastRowUsed()!.RowNumber();

        Assert.Equal("Employee", sheet.Cell(1, 1).GetString());
        Assert.Equal("Period", sheet.Cell(1, 2).GetString());
        Assert.Equal("Status", sheet.Cell(1, 7).GetString());
        Assert.Equal("TOTAL", sheet.Cell(lastRow, 1).GetString());

        var exportedNames = new List<string>();
        for (var row = 2; row < lastRow; row++)
        {
            exportedNames.Add(sheet.Cell(row, 1).GetString());
        }

        var pagedNames = paged.Data.Items
            .Select(x => x.EmployeeName)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            pagedNames,
            exportedNames.OrderBy(x => x, StringComparer.Ordinal).ToList());

        var expectedGross = paged.Data.Items.Sum(x => x.GrossSalary);
        var expectedNet = paged.Data.Items.Sum(x => x.NetSalary);

        Assert.Equal(expectedGross, sheet.Cell(lastRow, 3).GetValue<decimal>());
        Assert.Equal(expectedNet, sheet.Cell(lastRow, 6).GetValue<decimal>());
    }

    [Fact]
    public async Task PdfExport_ProducesBytes_ForSameFilter()
    {
        var dept = AddDepartment("SALES");
        var period = AddPeriod(2026, 1);
        var employee = AddEmployee("emp", dept);

        AddPayroll(employee, period, PayrollStatus.Paid, 5000m, 300m, 200m, 5100m);

        var filter = FilterFor(departmentId: dept.Id);

        var pdfService = new PayrollRecordsPdfService(_queries);
        var pdfBytes = await pdfService.GenerateAsync(filter);

        Assert.NotNull(pdfBytes);
        Assert.NotEmpty(pdfBytes);
        Assert.True(pdfBytes.Length > 4);
        Assert.Equal((byte)'%', pdfBytes[0]);
        Assert.Equal((byte)'P', pdfBytes[1]);
    }

    // =========================================================
    // Relational SQL translation (inspection only, no connection)
    // =========================================================

    [Fact]
    public void SalaryRecordsQueries_TranslateToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to translate the
        // expression trees; no connection to any database is opened. This
        // guards the paged query (Department WHERE + count/offset) and the
        // unpaged export query (Department WHERE, no offset) against EF
        // translation errors the InMemory provider cannot detect.
        var sqlServerOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;" +
                "Database=unused_translation_check;" +
                "Trusted_Connection=True;TrustServerCertificate=True;")
            .Options;

        using var relationalContext = new ApplicationDbContext(sqlServerOptions);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollProfile>())
            .CreateMapper();

        static IQueryable<Payroll> ApplyFilter(
            IQueryable<Payroll> query,
            int departmentId,
            PayrollStatus status)
        {
            return query
                .Where(x => x.PayrollPeriodId == 1)
                .Where(x => x.Employee.DepartmentId == departmentId)
                .Where(x => x.Status == status);
        }

        var pagedItemsSql = ApplyFilter(
                relationalContext.Payrolls.AsQueryable(), 5, PayrollStatus.Paid)
            .OrderByDescending(x => x.Id)
            .ProjectTo<PayrollListDto>(mapper.ConfigurationProvider)
            .Skip(0)
            .Take(20)
            .ToQueryString();

        var countSql = ApplyFilter(
                relationalContext.Payrolls.AsQueryable(), 5, PayrollStatus.Paid)
            .ToQueryString();

        var unpagedSql = ApplyFilter(
                relationalContext.Payrolls.AsQueryable(), 5, PayrollStatus.Paid)
            .OrderByDescending(x => x.Id)
            .ProjectTo<PayrollListDto>(mapper.ConfigurationProvider)
            .ToQueryString();

        Assert.Contains("DepartmentId", pagedItemsSql, StringComparison.Ordinal);
        Assert.Contains("OFFSET", pagedItemsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DepartmentId", countSql, StringComparison.Ordinal);
        Assert.Contains("Status", countSql, StringComparison.Ordinal);
        Assert.Contains("DepartmentId", unpagedSql, StringComparison.Ordinal);
        Assert.DoesNotContain("OFFSET", unpagedSql, StringComparison.OrdinalIgnoreCase);
    }
}
