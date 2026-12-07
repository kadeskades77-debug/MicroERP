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
// Evaluation Reports - pagination clamping (D5, backend half)
// NormalizePageNumber / NormalizePageSize are shared by the four
// paged report queries. These tests pin their observable effect on
// the report queries themselves:
//   - PageNumber below 1 is normalized to 1 (returns the first page)
//   - PageSize below 1 falls back to the default of 20
//   - PageSize above the maximum of 100 is clamped to 100
//   - TotalCount is never affected by the requested page window
// The frontend half of D5 (resetting the page to 0/first on filter
// change) has no test runner in the frontend repo and is not
// covered here. Scope rejection of the report queries is covered by
// EmployeeEvaluationReportScopeGuardTests (D1) and is not duplicated.
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class EmployeeEvaluationReportPaginationClampingTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    private readonly string _evaluatorId;

    public EmployeeEvaluationReportPaginationClampingTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-pagination-{Guid.NewGuid()}")
                .Options;

        _context =
            new ApplicationDbContext(
                options,
                new FakeCurrentUser());

        _queries =
            new EmployeeEvaluationQueries(
                _context,
                new EvaluationCalculationService());

        _evaluatorId =
            AddUser("Report Evaluator");
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // 1. PageNumber below 1 -> first page
    // =========================================================

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task AllEmployeesReport_PageNumberBelowOne_IsNormalizedToFirstPage(
        int pageNumber)
    {
        SeedThreeEvaluationRows();

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = pageNumber,
                    PageSize = 2,
                });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Data.PageNumber);
        Assert.Equal(3, result.Data.TotalCount);
        Assert.Equal(2, result.Data.Items.Count);

        var firstPage =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = 2,
                });

        Assert.True(firstPage.Success, firstPage.Message);
        Assert.NotNull(firstPage.Data);

        Assert.Equal(
            firstPage.Data.Items.Select(x => x.EmployeeName),
            result.Data.Items.Select(x => x.EmployeeName));
    }


    // =========================================================
    // 2. PageSize below 1 -> 20, above 100 -> 100
    // =========================================================

    [Theory]
    [InlineData(-5, 20)]
    [InlineData(0, 20)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(101, 100)]
    [InlineData(500, 100)]
    public async Task AllEmployeesReport_PageSize_IsNormalized(
        int requestedPageSize,
        int expectedPageSize)
    {
        SeedThreeEvaluationRows();

        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                new EmployeeEvaluationReportFilterDto
                {
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 1,
                    PageSize = requestedPageSize,
                });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(expectedPageSize, result.Data.PageSize);

        // The page window never changes how many rows exist
        Assert.Equal(3, result.Data.TotalCount);

        Assert.Equal(
            Math.Min(3, expectedPageSize),
            result.Data.Items.Count);
    }


    // =========================================================
    // 3. The other paged report queries clamp the same way
    // =========================================================

    [Fact]
    public async Task DepartmentAndHistoryReport_PageInputs_AreNormalized()
    {
        var department = AddDepartment("Engineering");
        var employee = AddEmployee("Maria Stone", department);

        var period = AddClosedPeriod(PastYear, Month, 1);
        var template = AddTemplate();

        AddEvaluation(employee, period, template, 75m);

        var departmentResult =
            await _queries.GetDepartmentReportPagedAsync(
                new EmployeeEvaluationDepartmentReportFilterDto
                {
                    DepartmentId = department.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = 0,
                    PageSize = 500,
                });

        Assert.True(departmentResult.Success, departmentResult.Message);
        Assert.NotNull(departmentResult.Data);
        Assert.Equal(1, departmentResult.Data.PageNumber);
        Assert.Equal(100, departmentResult.Data.PageSize);
        Assert.Equal(1, departmentResult.Data.TotalCount);
        Assert.Single(departmentResult.Data.Items);

        var historyResult =
            await _queries.GetHistoryReportPagedAsync(
                new EmployeeEvaluationHistoryReportFilterDto
                {
                    EmployeeId = employee.Id,
                    Year = PastYear,
                    Period = EvaluationReportPeriod.Monthly,
                    Month = Month,
                    PageNumber = -2,
                    PageSize = 0,
                });

        Assert.True(historyResult.Success, historyResult.Message);
        Assert.NotNull(historyResult.Data);
        Assert.Equal(1, historyResult.Data.PageNumber);
        Assert.Equal(20, historyResult.Data.PageSize);
        Assert.Equal(1, historyResult.Data.TotalCount);
        Assert.Single(historyResult.Data.Items);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private void SeedThreeEvaluationRows()
    {
        var department = AddDepartment("Engineering");

        var period = AddClosedPeriod(PastYear, Month, 1);
        var template = AddTemplate();

        var maria = AddEmployee("Maria Stone", department);
        var adam = AddEmployee("Adam Baker", department);
        var zoe = AddEmployee("Zoe Turner", department);

        AddEvaluation(adam, period, template, 75m);
        AddEvaluation(maria, period, template, 85m);
        AddEvaluation(zoe, period, template, 65m);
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

    private EvaluationPeriod AddClosedPeriod(
        int year,
        int month,
        int day)
    {
        var period = new EvaluationPeriod
        {
            Name = $"Period {year}-{month:00}-{day:00}",
            StartDate = new DateOnly(year, month, day),
            EndDate = new DateOnly(
                year,
                month,
                DateTime.DaysInMonth(year, month)),
            Status = EvaluationPeriodStatus.Closed,
        };

        _context.EvaluationPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private EvaluationTemplate AddTemplate()
    {
        var template = new EvaluationTemplate
        {
            Name = "Template " + Guid.NewGuid().ToString("N")[..8],
        };

        var criterion = new EvaluationCriterion
        {
            Name = "Quality",
            MaxScore = 100m,
            Weight = 1m,
            SortOrder = 1,
            Source = EvaluationCriterionSource.Manual,
            Template = template,
        };

        template.Criteria.Add(criterion);

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        return template;
    }

    private void AddEvaluation(
        Employee employee,
        EvaluationPeriod period,
        EvaluationTemplate template,
        decimal totalScore)
    {
        _context.EmployeeEvaluations.Add(
            new EmployeeEvaluation
            {
                EmployeeId = employee.Id,
                EvaluatorId = _evaluatorId,
                PeriodId = period.Id,
                TemplateId = template.Id,
                TotalScore = totalScore,
                FinalRate = FinalRate.Good,
                Status = EmployeeEvaluationStatus.Approved,
            });

        _context.SaveChanges();
    }
}
