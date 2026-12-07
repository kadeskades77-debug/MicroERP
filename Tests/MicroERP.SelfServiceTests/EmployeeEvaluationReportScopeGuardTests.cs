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
// Evaluation Reports - Closed Period Scope Guard (D1)
// EnsureReportScopeIsClosedAsync is shared by the four report
// queries and the four Excel export methods, so the guard facts
// are asserted through both call families: scope with an existing
// Closed period is accepted; existing Open period, missing period
// and future period are rejected with the same messages.
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class EmployeeEvaluationReportScopeGuardTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private const string MissingPeriodMessage =
        "No evaluation period exists for the requested scope. Only closed evaluation periods are available for reports.";

    private const string NotClosedMessage =
        "The requested scope includes an evaluation period that is not closed. Only closed evaluation periods are available for reports.";

    private const string FutureMessage =
        "Future evaluation periods cannot be used for reports.";

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationReportScopeGuardTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-scope-{Guid.NewGuid()}")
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
    // Helpers
    // =========================================================

    private EvaluationPeriod AddPeriod(
        int year,
        int month,
        EvaluationPeriodStatus status)
    {
        var period = new EvaluationPeriod
        {
            Name = $"Period {year}-{month:00}",

            StartDate = new DateOnly(year, month, 1),

            EndDate = new DateOnly(
                year,
                month,
                DateTime.DaysInMonth(year, month)),

            Status = status,
        };

        _context.EvaluationPeriods.Add(period);

        _context.SaveChanges();

        return period;
    }

    // The Excel export returns Failure on an empty result set, so the
    // "closed period accepted" tests must seed one Approved evaluation
    // inside the scope to observe the success path past the guard.
    private void AddApprovedEvaluation(EvaluationPeriod period)
    {
        var department = new Department
        {
            Code = "D1",
            NameAr = "D1",
            NameEn = "Engineering",
        };

        _context.Departments.Add(department);
        _context.SaveChanges();

        var userId = $"eval-user-{Guid.NewGuid()}";

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = "Test Employee",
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

        _context.EmployeeEvaluations.Add(
            new EmployeeEvaluation
            {
                EmployeeId = employee.Id,
                Employee = employee,
                EvaluatorId = userId,
                PeriodId = period.Id,
                Period = period,
                TemplateId = 1,
                TotalScore = 85m,
                FinalRate = FinalRate.Good,
                Status = EmployeeEvaluationStatus.Approved,
            });

        _context.SaveChanges();
    }

    private static (int Year, int Month) NextMonthScope()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var firstOfNextMonth =
            new DateOnly(today.Year, today.Month, 1)
                .AddMonths(1);

        return (firstOfNextMonth.Year, firstOfNextMonth.Month);
    }

    private static EmployeeEvaluationReportFilterDto
        AllEmployeesFilter(
            int? year = null,
            int month = Month)
    {
        return new EmployeeEvaluationReportFilterDto
        {
            Year = year ?? PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = month,
            PageNumber = 1,
            PageSize = 20,
        };
    }

    private static EmployeeEvaluationMonthlyReportFilterDto
        MonthlyFilter(int? year = null, int month = Month)
    {
        return new EmployeeEvaluationMonthlyReportFilterDto
        {
            EmployeeId = 7,
            Year = year ?? PastYear,
            Month = month,
        };
    }

    private static EmployeeEvaluationExcelFilterDto
        AllEmployeesExcelFilter(
            int? year = null,
            int month = Month)
    {
        return new EmployeeEvaluationExcelFilterDto
        {
            Year = year ?? PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = month,
        };
    }

    private static EmployeeEvaluationHistoryExcelFilterDto
        HistoryExcelFilter(
            int? year = null,
            int month = Month)
    {
        return new EmployeeEvaluationHistoryExcelFilterDto
        {
            EmployeeId = 7,
            Year = year ?? PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = month,
        };
    }

    private static DepartmentEvaluationExcelFilterDto
        DepartmentExcelFilter(
            int? year = null,
            int month = Month)
    {
        return new DepartmentEvaluationExcelFilterDto
        {
            DepartmentId = 1,
            Year = year ?? PastYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = month,
        };
    }


    // =========================================================
    // 1. Existing Closed period -> accepted
    // =========================================================

    [Fact]
    public async Task AllEmployeesQuery_Accepts_ExistingClosedPeriod()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
    }

    [Fact]
    public async Task MonthlyQuery_Accepts_ExistingClosedPeriod()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetMonthlyReportAsync(
                MonthlyFilter());

        Assert.True(result.Success);
    }

    [Fact]
    public async Task AllEmployeesExcel_Accepts_ExistingClosedPeriod()
    {
        var period = AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Closed);

        AddApprovedEvaluation(period);

        var result =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
    }


    // =========================================================
    // 2. Existing Open period -> rejected
    // =========================================================

    [Fact]
    public async Task AllEmployeesQuery_Rejects_ExistingOpenPeriod()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Open);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task AllEmployeesQuery_Rejects_DraftPeriod()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Draft);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
    }

    [Fact]
    public async Task HistoryExcel_Rejects_ExistingOpenPeriod()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Open);

        var result =
            await _queries.GetEmployeeHistoryForExcelAsync(
                HistoryExcelFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
    }


    // =========================================================
    // 3. Missing period -> rejected
    // =========================================================

    [Fact]
    public async Task AllEmployeesQuery_Rejects_MissingPeriod()
    {
        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task MonthlyQuery_Rejects_MissingPeriod()
    {
        var result =
            await _queries.GetMonthlyReportAsync(
                MonthlyFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }

    [Fact]
    public async Task AllEmployeesExcel_Rejects_MissingPeriod()
    {
        var result =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }

    [Fact]
    public async Task HistoryExcel_Rejects_MissingPeriod()
    {
        var result =
            await _queries.GetEmployeeHistoryForExcelAsync(
                HistoryExcelFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }

    [Fact]
    public async Task DepartmentExcel_Rejects_MissingPeriod()
    {
        var result =
            await _queries.GetDepartmentForExcelAsync(
                DepartmentExcelFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }

    [Fact]
    public async Task AllEmployeesQuery_Rejects_MissingPeriod_ForYearlyScope()
    {
        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Yearly,
                    PageNumber = 1,
                    PageSize = 20,
                });

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }


    // =========================================================
    // 4. Future period -> rejected (query + export)
    // =========================================================

    [Fact]
    public async Task AllEmployeesQuery_Rejects_FutureClosedPeriod()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(year, month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
    }

    [Fact]
    public async Task AllEmployeesExcel_Rejects_FutureClosedPeriod()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter(year, month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
    }

    [Fact]
    public async Task AllEmployeesQuery_Rejects_FutureOpenPeriod()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Open);

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter(year, month));

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
    }


    // =========================================================
    // 5. Queries and Excel exports enforce the same validation
    // =========================================================

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task QueryAndExport_Enforce_SameStatusRejection(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var queryResult =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        var excelResult =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.False(queryResult.Success);
        Assert.False(excelResult.Success);
        Assert.Equal(queryResult.Message, excelResult.Message);
        Assert.Equal(NotClosedMessage, excelResult.Message);
    }

    [Fact]
    public async Task QueryAndExport_Enforce_SameMissingPeriodRejection()
    {
        var queryResult =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        var excelResult =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        var historyExcelResult =
            await _queries.GetEmployeeHistoryForExcelAsync(
                HistoryExcelFilter());

        var departmentExcelResult =
            await _queries.GetDepartmentForExcelAsync(
                DepartmentExcelFilter());

        Assert.False(queryResult.Success);
        Assert.Equal(MissingPeriodMessage, queryResult.Message);
        Assert.Equal(MissingPeriodMessage, excelResult.Message);
        Assert.Equal(MissingPeriodMessage, historyExcelResult.Message);
        Assert.Equal(MissingPeriodMessage, departmentExcelResult.Message);
    }

    [Fact]
    public async Task QueryAndExport_Enforce_SameClosedAcceptance()
    {
        var period = AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Closed);

        AddApprovedEvaluation(period);

        var queryResult =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        var excelResult =
            await _queries.GetForExcelAsync(
                AllEmployeesExcelFilter());

        Assert.True(queryResult.Success, queryResult.Message);
        Assert.True(excelResult.Success, excelResult.Message);
    }
}
