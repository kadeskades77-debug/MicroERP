using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Evaluation Reports - legitimate empty results (D2) and
// export failure messages (D2/D3 wire contract)
//
// D2 (backend half): a valid closed scope with no matching rows
// must be reported as a SUCCESSFUL empty page (items empty, not an
// error), and the monthly screen query reports "no row" as a
// successful null - the "missing period / not closed" rejections are
// covered by EmployeeEvaluationReportScopeGuardTests (D1) and are
// not duplicated here.
//
// D3 (service/result layer): the Excel export queries must fail with
// a MEANINGFUL, non-empty Message - that is the text the frontend
// now surfaces through getApiErrorMessageAsync. The controller-level
// BadRequest(string) shape cannot be covered here (no Mvc.Testing
// reference in this test project), so the service and result layers
// are asserted instead.
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class EmployeeEvaluationReportEmptyAndExportFailureTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private const string EmptyExportMessage =
        "No employee evaluations found for the specified criteria.";

    private const string EmptyHistoryExportMessage =
        "No approved employee evaluations found for the specified criteria.";

    private const string EmptyDepartmentExportMessage =
        "No department evaluations found for the specified criteria.";

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationReportEmptyAndExportFailureTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-empty-{Guid.NewGuid()}")
                .Options;

        _context =
            new ApplicationDbContext(
                options,
                new FakeCurrentUser());

        _queries =
            new EmployeeEvaluationQueries(
                _context,
                new EvaluationCalculationService());
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // D2. Legitimate empty results stay successful
    // =========================================================

    [Fact]
    public async Task AllEmployeesQuery_EmptyScope_ReturnsSuccessWithEmptyPage()
    {
        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 20,
                });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.NotNull(result.Data.Items);
        Assert.Empty(result.Data.Items);
        Assert.Equal(0, result.Data.TotalCount);
        Assert.Equal(1, result.Data.PageNumber);
        Assert.Equal(20, result.Data.PageSize);
    }

    [Fact]
    public async Task HistoryQuery_EmptyScope_ReturnsSuccessWithEmptyPage()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetHistoryReportPagedAsync(
                new EmployeeEvaluationHistoryReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 20,
                });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data.Items);
        Assert.Equal(0, result.Data.TotalCount);
        Assert.Equal(1, result.Data.PageNumber);
        Assert.Equal(20, result.Data.PageSize);
    }

    [Fact]
    public async Task DepartmentQuery_EmptyScope_ReturnsSuccessWithEmptyPage()
    {
        var department = AddDepartment("Engineering");

        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetDepartmentReportPagedAsync(
                new EmployeeEvaluationDepartmentReportFilterDto
                {
                    DepartmentId = department.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 20,
                });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data.Items);
        Assert.Equal(0, result.Data.TotalCount);
        Assert.Equal(1, result.Data.PageNumber);
        Assert.Equal(20, result.Data.PageSize);
    }

    [Fact]
    public async Task MonthlyQuery_NoEvaluation_ReturnsSuccessWithNullData()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetMonthlyReportAsync(
                new EmployeeEvaluationMonthlyReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Month = Month,
                });

        Assert.True(result.Success, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // D3. Export failures carry a meaningful message
    // =========================================================

    [Fact]
    public async Task AllEmployeesExport_NoData_FailsWithMeaningfulMessage()
    {
        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetForExcelAsync(
                new EmployeeEvaluationExcelFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(EmptyExportMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task HistoryExport_NoApprovedData_FailsWithMeaningfulMessage()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetEmployeeHistoryForExcelAsync(
                new EmployeeEvaluationHistoryExcelFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(EmptyHistoryExportMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task DepartmentExport_NoData_FailsWithMeaningfulMessage()
    {
        var department = AddDepartment("Engineering");

        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetDepartmentForExcelAsync(
                new DepartmentEvaluationExcelFilterDto
                {
                    DepartmentId = department.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(EmptyDepartmentExportMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task DepartmentExport_UnknownDepartment_FailsWithMeaningfulMessage()
    {
        AddClosedPeriod(PastYear, Month, 1);

        var result =
            await _queries.GetDepartmentForExcelAsync(
                new DepartmentEvaluationExcelFilterDto
                {
                    DepartmentId = 999999,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal("Department not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task AllEmployeesExport_InvalidYear_FailsWithMeaningfulMessage()
    {
        var result =
            await _queries.GetForExcelAsync(
                new EmployeeEvaluationExcelFilterDto
                {
                    Year = 0,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal("Year must be greater than zero.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task ExportService_FailedRequest_PropagatesMessageWithoutGeneratingAFile()
    {
        AddClosedPeriod(PastYear, Month, 1);

        var service =
            new EmployeeEvaluationExcelExportService(
                _queries,
                new ThrowingExcelExportService());

        var result =
            await service.ExportAllEmployeesAsync(
                new EmployeeEvaluationExcelFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(EmptyExportMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // Helpers
    // =========================================================

    /// <summary>
    /// A failed export must never reach Excel generation; if it does,
    /// the stub throws and the test fails.
    /// </summary>
    private sealed class ThrowingExcelExportService : IExcelExportService
    {
        public byte[] Export(ExcelSheetData sheet) =>
            throw new InvalidOperationException(
                "Excel generation must not run for a failed export request.");

        public byte[] Export(IEnumerable<ExcelSheetData> sheets) =>
            throw new InvalidOperationException(
                "Excel generation must not run for a failed export request.");
    }

    private string AddUser(string fullName)
    {
        var userId =
            "user-" + Guid.NewGuid().ToString("N")[..10];

        _context.Users.Add(
            new ApplicationUser
            {
                Id = userId,
                UserName = userId,
                FullName = fullName,
            });

        _context.SaveChanges();

        return userId;
    }

    private Department AddDepartment(string nameEn)
    {
        var suffix =
            Guid.NewGuid().ToString("N")[..8];

        var department = new Department
        {
            Code = "D" + suffix,
            NameAr = "Department " + suffix,
            NameEn = nameEn,
        };

        _context.Departments.Add(department);
        _context.SaveChanges();

        return department;
    }

    private Employee AddEmployee(
        string fullName,
        Department department)
    {
        var userId =
            AddUser(fullName);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            DepartmentId = department.Id,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private void AddClosedPeriod(
        int year,
        int month,
        int day)
    {
        _context.EvaluationPeriods.Add(
            new EvaluationPeriod
            {
                Name = $"Period {year}-{month:00}-{day:00}",
                StartDate = new DateOnly(year, month, day),
                EndDate = new DateOnly(
                    year,
                    month,
                    DateTime.DaysInMonth(year, month)),
                Status = EvaluationPeriodStatus.Closed,
            });

        _context.SaveChanges();
    }
}
