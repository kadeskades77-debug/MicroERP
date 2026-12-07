using System.Text;
using AutoMapper;
using MicroERP.Application.Common.Excel.Services;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Mappers;
using MicroERP.Application.Features.Payrolls.Reports.Queries;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// D4 (export empty-data contract): an export service whose requested
/// period/scope holds no payroll records must throw
/// <see cref="InvalidOperationException"/> and take the existing
/// export-failure path instead of producing a file. Report/data queries
/// stay Success-on-empty (D2, see PayrollReportQueriesEmptyTests); only
/// the export services are guarded here. Uses the established EF InMemory
/// test infrastructure; no application database is touched.
/// </summary>
public sealed class PayrollExportEmptyTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PayrollReportQueries _queries;
    private readonly FakePayrollQueries _payrollQueries;
    private readonly PayrollExcelExportService _excelExport;
    private readonly PayrollStatisticsPdfService _statisticsPdf;
    private readonly PayrollSummaryPdfService _summaryPdf;
    private readonly PayrollDetailsPdfService _detailsPdf;
    private readonly PayrollComparisonPdfService _comparisonPdf;
    private readonly PayrollTrendPdfService _trendPdf;
    private readonly AttendanceDeductionPdfService _attendancePdf;
    private readonly BankTransferPdfService _bankTransferPdf;
    private readonly PayrollRecordsPdfService _recordsPdf;

    public PayrollExportEmptyTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-export-empty-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        IMapper mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollReportProfile>())
            .CreateMapper();

        _queries = new PayrollReportQueries(_context, mapper);
        _payrollQueries = new FakePayrollQueries();
        _excelExport = new PayrollExcelExportService(
            _queries,
            new ExcelExportService(),
            _payrollQueries);

        _statisticsPdf = new PayrollStatisticsPdfService(_queries);
        _summaryPdf = new PayrollSummaryPdfService(_queries);
        _detailsPdf = new PayrollDetailsPdfService(_queries);
        _comparisonPdf = new PayrollComparisonPdfService(_queries);
        _trendPdf = new PayrollTrendPdfService(_queries);
        _attendancePdf = new AttendanceDeductionPdfService(_queries);
        _bankTransferPdf = new BankTransferPdfService(_queries);
        _recordsPdf = new PayrollRecordsPdfService(_payrollQueries);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // =========================================================
    // Fakes
    // =========================================================

    private sealed class FakePayrollQueries : IPayrollQueries
    {
        public Result<List<PayrollListDto>>? AllPayrolls { get; set; }

        public Task<Result<PagedResult<PayrollListDto>>> GetPagedAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<List<PayrollListDto>>> GetAllAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken)
            => Task.FromResult(
                AllPayrolls
                ?? Result<List<PayrollListDto>>.Succeeded([]));

        public Task<Result<List<PayrollPeriodDto>>> GetPeriodsAsync(
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<PayrollPeriodDto?>> GetPeriodByIdAsync(
            int id,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<List<PayrollListDto>>> GetByPeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<MicroERP.Application.Features.Payrolls.DTOs.PayrollDetailsDto>> GetDetailsAsync(
            int payrollId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<List<PayrollListDto>>> GetByEmployeeAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<List<PayrollListDto>>> GetPaidPayrollsAsync(
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<PayslipDto>> GetPayslipAsync(
            int payrollId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MyPayslipDto?> GetMyPayslipAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<List<MyPayslipListItemDto>> GetMyPayslipsAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<PayrollValidationResultDto>> ValidatePeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // =========================================================
    // Seed helpers (mirrors PayrollReportQueriesEmptyTests)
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

    private SalaryComponent AddSalaryComponent(string code)
    {
        var component = new SalaryComponent
        {
            Code = code,
            NameAr = code,
            NameEn = code,
            Type = SalaryComponentType.Basic,
            CalculationType = CalculationType.FixedAmount,
            IsTaxable = false,
            IsAttendanceRelated = false,
            IsDefault = false,
        };

        _context.SalaryComponents.Add(component);
        _context.SaveChanges();

        return component;
    }

    private PayrollItem AddPayrollItem(
        Payroll payroll,
        string itemName,
        SalaryComponentType type,
        decimal amount,
        PayrollItemSource source,
        SalaryComponent? component = null)
    {
        var item = new PayrollItem
        {
            PayrollId = payroll.Id,
            Payroll = payroll,
            ItemName = itemName,
            Type = type,
            Amount = amount,
            Source = source,
            SalaryComponentId = component?.Id,
            SalaryComponent = component,
        };

        _context.PayrollItems.Add(item);
        _context.SaveChanges();

        return item;
    }

    // =========================================================
    // Result assertions
    // =========================================================

    private static void AssertWorkbook(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
        // .xlsx is a ZIP container: starts with "PK".
        Assert.Equal(0x50, bytes[0]);
        Assert.Equal(0x4B, bytes[1]);
    }

    private static void AssertPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
    }

    // =========================================================
    // Statistics — empty data throws (D4)
    // =========================================================

    [Fact]
    public async Task StatisticsExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 10);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportPayrollStatisticsAsync(
                new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task StatisticsPdf_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 10);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _statisticsPdf.GenerateAsync(
                new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task StatisticsExport_PeriodWithRows_ProducesWorkbook()
    {
        var department = AddDepartment("D1");
        var employee = AddEmployee("u-stat-1", department);
        var period = AddPeriod(2026, 9);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var bytes = await _excelExport.ExportPayrollStatisticsAsync(
            new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    [Fact]
    public async Task StatisticsPdf_PeriodWithRows_ProducesPdf()
    {
        var department = AddDepartment("D1");
        var employee = AddEmployee("u-stat-2", department);
        var period = AddPeriod(2026, 9);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var bytes = await _statisticsPdf.GenerateAsync(
            new PayrollStatisticsFilterDto { PayrollPeriodId = period.Id });

        AssertPdf(bytes);
    }

    // =========================================================
    // Summary — empty data throws (D4)
    // =========================================================

    [Fact]
    public async Task SummaryExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 7);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportPayrollSummaryAsync(
                new PayrollSummaryFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task SummaryPdf_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 7);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _summaryPdf.GenerateAsync(
                new PayrollSummaryFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task SummaryExport_PeriodWithRows_ProducesWorkbook()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("u-sum-1", department);
        var period = AddPeriod(2026, 6);
        AddPayroll(employee, period, gross: 1000m, net: 750m);

        var bytes = await _excelExport.ExportPayrollSummaryAsync(
            new PayrollSummaryFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    [Fact]
    public async Task SummaryPdf_PeriodWithRows_ProducesPdf()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("u-sum-2", department);
        var period = AddPeriod(2026, 6);
        AddPayroll(employee, period, gross: 1000m, net: 750m);

        var bytes = await _summaryPdf.GenerateAsync(
            new PayrollSummaryFilterDto { PayrollPeriodId = period.Id });

        AssertPdf(bytes);
    }

    // =========================================================
    // Trend — empty data throws (D4); PDF guard is verify-only
    // =========================================================

    [Fact]
    public async Task TrendExport_YearWithNoPayrolls_Throws()
    {
        // An existing period proves the year is a valid scope; with no
        // payroll rows the export must fail instead of producing a file.
        AddPeriod(2026, 11);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportPayrollTrendAsync(
                new PayrollTrendFilterDto { Year = 2026 }));

        Assert.Equal("No payroll trend data found for this year.", ex.Message);
    }

    [Fact]
    public async Task TrendPdf_YearWithNoPayrolls_Throws()
    {
        AddPeriod(2026, 11);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _trendPdf.GenerateAsync(
                new PayrollTrendFilterDto { Year = 2026 }));

        Assert.Equal("No payroll trend data found for this year.", ex.Message);
    }

    [Fact]
    public async Task TrendExport_YearWithPayrolls_ProducesWorkbook()
    {
        var department = AddDepartment("D3");
        var employee = AddEmployee("u-trend-1", department);
        var period = AddPeriod(2026, 8);
        AddPayroll(employee, period, gross: 500m, net: 400m);

        var bytes = await _excelExport.ExportPayrollTrendAsync(
            new PayrollTrendFilterDto { Year = 2026 });

        AssertWorkbook(bytes);
    }

    // =========================================================
    // Attendance deductions — empty data throws (D4);
    // PDF guard is verify-only
    // =========================================================

    [Fact]
    public async Task AttendanceExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 5);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportAttendanceDeductionReportAsync(
                new AttendanceDeductionReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No attendance deduction records found.", ex.Message);
    }

    [Fact]
    public async Task AttendancePdf_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 5);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _attendancePdf.GenerateAsync(
                new AttendanceDeductionReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No attendance deduction records found.", ex.Message);
    }

    [Fact]
    public async Task AttendanceExport_PeriodWithDeductionRows_ProducesWorkbook()
    {
        var department = AddDepartment("D4");
        var employee = AddEmployee("u-att-1", department);
        var period = AddPeriod(2026, 5);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 950m);
        AddPayrollItem(
            payroll,
            itemName: "Absent deduction",
            type: SalaryComponentType.Deduction,
            amount: 50m,
            source: PayrollItemSource.Attendance);

        var bytes = await _excelExport.ExportAttendanceDeductionReportAsync(
            new AttendanceDeductionReportFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    // =========================================================
    // Salary components — empty data throws (D4)
    // =========================================================

    [Fact]
    public async Task SalaryComponentsExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 4);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportSalaryComponentReportAsync(
                new SalaryComponentReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task SalaryComponentsExport_PeriodWithComponentRows_ProducesWorkbook()
    {
        var department = AddDepartment("D5");
        var employee = AddEmployee("u-comp-1", department);
        var period = AddPeriod(2026, 4);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 1000m);
        var component = AddSalaryComponent("BASIC");
        AddPayrollItem(
            payroll,
            itemName: "Basic Salary",
            type: SalaryComponentType.Basic,
            amount: 1000m,
            source: PayrollItemSource.SalaryComponent,
            component: component);

        var bytes = await _excelExport.ExportSalaryComponentReportAsync(
            new SalaryComponentReportFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    // =========================================================
    // Salary records — empty data throws (D4);
    // PDF guard is verify-only
    // =========================================================

    [Fact]
    public async Task SalaryRecordsExport_EmptyQueryResult_Throws()
    {
        var period = AddPeriod(2026, 3);
        _payrollQueries.AllPayrolls = Result<List<PayrollListDto>>.Succeeded([]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportSalaryRecordsAsync(
                new PayrollFilterDto { PeriodId = period.Id }));

        Assert.Equal("No salary records found.", ex.Message);
    }

    [Fact]
    public async Task SalaryRecordsPdf_EmptyQueryResult_Throws()
    {
        var period = AddPeriod(2026, 3);
        _payrollQueries.AllPayrolls = Result<List<PayrollListDto>>.Succeeded([]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _recordsPdf.GenerateAsync(
                new PayrollFilterDto { PeriodId = period.Id }));

        Assert.Equal("No salary records found.", ex.Message);
    }

    [Fact]
    public async Task SalaryRecordsExport_NonEmptyQueryResult_ProducesWorkbook()
    {
        var period = AddPeriod(2026, 3);
        _payrollQueries.AllPayrolls = Result<List<PayrollListDto>>.Succeeded(
        [
            new PayrollListDto
            {
                Id = 1,
                EmployeeId = 1,
                EmployeeName = "Employee A",
                Department = "Engineering",
                PayrollPeriodId = period.Id,
                Period = "03/2026",
                GrossSalary = 1000m,
                TotalAllowances = 0m,
                TotalDeductions = 200m,
                NetSalary = 800m,
                Status = PayrollStatus.Paid,
            },
        ]);

        var bytes = await _excelExport.ExportSalaryRecordsAsync(
            new PayrollFilterDto { PeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    // =========================================================
    // Payroll details — empty item list throws (D4)
    // =========================================================

    [Fact]
    public async Task DetailsExport_PayrollWithNoItems_Throws()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("u-det-1", department);
        var period = AddPeriod(2026, 2);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 800m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportPayrollDetailsAsync(
                new PayrollDetailsFilterDto { PayrollId = payroll.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task DetailsPdf_PayrollWithNoItems_Throws()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("u-det-2", department);
        var period = AddPeriod(2026, 2);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 800m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _detailsPdf.GenerateAsync(
                new PayrollDetailsFilterDto { PayrollId = payroll.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task DetailsExport_PayrollWithItems_ProducesWorkbook()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("u-det-3", department);
        var period = AddPeriod(2026, 2);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 800m);
        var component = AddSalaryComponent("BASIC-2");
        AddPayrollItem(
            payroll,
            itemName: "Basic Salary",
            type: SalaryComponentType.Basic,
            amount: 1000m,
            source: PayrollItemSource.SalaryComponent,
            component: component);

        var bytes = await _excelExport.ExportPayrollDetailsAsync(
            new PayrollDetailsFilterDto { PayrollId = payroll.Id });

        AssertWorkbook(bytes);
    }

    [Fact]
    public async Task DetailsPdf_PayrollWithItems_ProducesPdf()
    {
        var department = AddDepartment("D6");
        var employee = AddEmployee("u-det-4", department);
        var period = AddPeriod(2026, 2);
        var payroll = AddPayroll(employee, period, gross: 1000m, net: 800m);
        var component = AddSalaryComponent("BASIC-3");
        AddPayrollItem(
            payroll,
            itemName: "Basic Salary",
            type: SalaryComponentType.Basic,
            amount: 1000m,
            source: PayrollItemSource.SalaryComponent,
            component: component);

        var bytes = await _detailsPdf.GenerateAsync(
            new PayrollDetailsFilterDto { PayrollId = payroll.Id });

        AssertPdf(bytes);
    }

    // =========================================================
    // Comparison — empty employee list throws (D4)
    // =========================================================

    [Fact]
    public async Task ComparisonExport_BothPeriodsWithNoPayrolls_Throws()
    {
        var basePeriod = AddPeriod(2026, 1);
        var comparisonPeriod = AddPeriod(2026, 2);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportPayrollComparisonAsync(
                new PayrollComparisonFilterDto
                {
                    BasePeriodId = basePeriod.Id,
                    ComparisonPeriodId = comparisonPeriod.Id,
                }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task ComparisonPdf_BothPeriodsWithNoPayrolls_Throws()
    {
        var basePeriod = AddPeriod(2026, 1);
        var comparisonPeriod = AddPeriod(2026, 2);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _comparisonPdf.GenerateAsync(
                new PayrollComparisonFilterDto
                {
                    BasePeriodId = basePeriod.Id,
                    ComparisonPeriodId = comparisonPeriod.Id,
                }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task ComparisonExport_PeriodsWithPayrolls_ProducesWorkbook()
    {
        var department = AddDepartment("D7");
        var employee = AddEmployee("u-cmp-1", department);
        var basePeriod = AddPeriod(2026, 1);
        var comparisonPeriod = AddPeriod(2026, 2);
        AddPayroll(employee, basePeriod, gross: 1000m, net: 800m);
        AddPayroll(employee, comparisonPeriod, gross: 1200m, net: 950m);

        var bytes = await _excelExport.ExportPayrollComparisonAsync(
            new PayrollComparisonFilterDto
            {
                BasePeriodId = basePeriod.Id,
                ComparisonPeriodId = comparisonPeriod.Id,
            });

        AssertWorkbook(bytes);
    }

    [Fact]
    public async Task ComparisonPdf_PeriodsWithPayrolls_ProducesPdf()
    {
        var department = AddDepartment("D7");
        var employee = AddEmployee("u-cmp-2", department);
        var basePeriod = AddPeriod(2026, 1);
        var comparisonPeriod = AddPeriod(2026, 2);
        AddPayroll(employee, basePeriod, gross: 1000m, net: 800m);
        AddPayroll(employee, comparisonPeriod, gross: 1200m, net: 950m);

        var bytes = await _comparisonPdf.GenerateAsync(
            new PayrollComparisonFilterDto
            {
                BasePeriodId = basePeriod.Id,
                ComparisonPeriodId = comparisonPeriod.Id,
            });

        AssertPdf(bytes);
    }

    // =========================================================
    // Adjustments — empty data throws (D4); the query itself is
    // Success-on-empty (D2), so the export service owns the guard.
    // =========================================================

    [Fact]
    public async Task AdjustmentsExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 12);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportAdjustmentReportAsync(
                new AdjustmentReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No adjustment records found.", ex.Message);
    }

    [Fact]
    public async Task AdjustmentsExport_NonexistentPeriod_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportAdjustmentReportAsync(
                new AdjustmentReportFilterDto { PayrollPeriodId = 999999 }));

        Assert.Equal("Payroll period not found.", ex.Message);
    }

    [Fact]
    public async Task AdjustmentsExport_PeriodWithRows_ProducesWorkbook()
    {
        var department = AddDepartment("D8");
        var employee = AddEmployee("u-adj-1", department);
        var period = AddPeriod(2026, 11);

        _context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = employee.Id,
            Employee = employee,
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            Type = AdjustmentType.Bonus,
            Title = "Attendance bonus",
            Amount = 150m,
            IsApplied = false,
        });
        _context.SaveChanges();

        var bytes = await _excelExport.ExportAdjustmentReportAsync(
            new AdjustmentReportFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    // =========================================================
    // Bank transfer — empty data throws (D4); the query itself is
    // Success-on-empty (D2), so the export services own the guard.
    // =========================================================

    [Fact]
    public async Task BankTransferExport_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 12);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportBankTransferReportAsync(
                new BankTransferReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task BankTransferPdf_ExistingPeriodWithNoRows_Throws()
    {
        var period = AddPeriod(2026, 12);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _bankTransferPdf.GenerateAsync(
                new BankTransferReportFilterDto { PayrollPeriodId = period.Id }));

        Assert.Equal("No payroll records found.", ex.Message);
    }

    [Fact]
    public async Task BankTransferExport_NonexistentPeriod_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _excelExport.ExportBankTransferReportAsync(
                new BankTransferReportFilterDto { PayrollPeriodId = 999999 }));

        Assert.Equal("Payroll period not found.", ex.Message);
    }

    [Fact]
    public async Task BankTransferExport_PeriodWithPayrolls_ProducesWorkbook()
    {
        var department = AddDepartment("D9");
        var employee = AddEmployee("u-bank-1", department);
        var period = AddPeriod(2026, 10);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var bytes = await _excelExport.ExportBankTransferReportAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = period.Id });

        AssertWorkbook(bytes);
    }

    [Fact]
    public async Task BankTransferPdf_PeriodWithPayrolls_ProducesPdf()
    {
        var department = AddDepartment("D10");
        var employee = AddEmployee("u-bank-2", department);
        var period = AddPeriod(2026, 10);
        AddPayroll(employee, period, gross: 1000m, net: 800m);

        var bytes = await _bankTransferPdf.GenerateAsync(
            new BankTransferReportFilterDto { PayrollPeriodId = period.Id });

        AssertPdf(bytes);
    }
}
