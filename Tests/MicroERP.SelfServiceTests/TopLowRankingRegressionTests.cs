using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;
using MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class TopLowRankingRegressionTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private const string MissingPeriodMessage =
        "No evaluation period found for the requested period.";

    private const string OpenPeriodMessage =
        "Only closed evaluation periods can be used for Top/Low reports.";

    private const string FuturePeriodMessage =
        "Future evaluation periods cannot be used for Top/Low reports.";

    private const string CountFailureMessage =
        "Ranking count must be between 1 and 20.";

    private readonly ApplicationDbContext _context;

    private readonly TopLowReportQueries _queries;

    private readonly Department _department;

    private readonly string _evaluatorId;

    public TopLowRankingRegressionTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"top-low-ranking-{Guid.NewGuid()}")
                .Options;

        _context =
            new ApplicationDbContext(
                options,
                new FakeCurrentUser());

        _queries =
            new TopLowReportQueries(_context);

        _department =
            AddDepartment("Engineering");

        _evaluatorId =
            AddUser("TopLow Evaluator");
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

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
        Department? department = null)
    {
        var userId =
            AddUser(fullName);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(PastYear - 1, 6, 1),
            UserId = userId,
            DepartmentId = (department ?? _department).Id,
            Status = EmployeeStatus.Active,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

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

    private EmployeeEvaluation AddEvaluation(
        EvaluationPeriod period,
        Employee employee,
        EmployeeEvaluationStatus status,
        decimal totalScore)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            Employee = employee,
            EvaluatorId = _evaluatorId,
            PeriodId = period.Id,
            Period = period,
            TemplateId = 1,
            TotalScore = totalScore,
            FinalRate = FinalRate.Good,
            Status = status,
        };

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }

    private static TopLowRankingFilterDto RankingFilter(
        EvaluationRankingType type = EvaluationRankingType.Top,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? year = null,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null,
        int? departmentId = null,
        int? count = null)
    {
        return new TopLowRankingFilterDto
        {
            Type = type,
            Period = period,
            Year = year ?? PastYear,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
            DepartmentId = departmentId,
            Count = count,
        };
    }

    private EvaluationPeriod SeedClosedPeriod()
    {
        return AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Closed);
    }

    private void SeedApprovedRankingPool(int employeeCount)
    {
        var period =
            SeedClosedPeriod();

        for (var i = 1; i <= employeeCount; i++)
        {
            var employee =
                AddEmployee($"Worker {i:00}");

            AddEvaluation(
                period,
                employee,
                EmployeeEvaluationStatus.Approved,
                10m + i);
        }
    }

    private void SeedOrderingFixture()
    {
        var period =
            SeedClosedPeriod();

        AddEvaluation(
            period,
            AddEmployee("Charlie"),
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            period,
            AddEmployee("Delta"),
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            period,
            AddEmployee("Alpha"),
            EmployeeEvaluationStatus.Approved,
            90m);

        AddEvaluation(
            period,
            AddEmployee("Bravo"),
            EmployeeEvaluationStatus.Approved,
            90m);

        AddEvaluation(
            period,
            AddEmployee("Echo"),
            EmployeeEvaluationStatus.Approved,
            80m);
    }


    // =========================================================
    // 1. Approved-only
    // =========================================================

    [Theory]
    [InlineData(EvaluationRankingType.Top)]
    [InlineData(EvaluationRankingType.Low)]
    public async Task TopLow_OnlyApprovedEvaluationsAppear(
        EvaluationRankingType type)
    {
        var period =
            SeedClosedPeriod();

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft,
            99m);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker"),
            EmployeeEvaluationStatus.Submitted,
            98m);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker"),
            EmployeeEvaluationStatus.Rejected,
            1m);

        AddEvaluation(
            period,
            AddEmployee("Approved High Worker"),
            EmployeeEvaluationStatus.Approved,
            90m);

        AddEvaluation(
            period,
            AddEmployee("Approved Low Worker"),
            EmployeeEvaluationStatus.Approved,
            10m);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(type: type, count: 5));

        Assert.True(result.Success, result.Message);

        var items = result.Data!;

        var names =
            items
                .Select(x => x.EmployeeName)
                .ToList();

        Assert.Equal(2, items.Count);
        Assert.Contains("Approved High Worker", names);
        Assert.Contains("Approved Low Worker", names);
        Assert.DoesNotContain("Draft Worker", names);
        Assert.DoesNotContain("Submitted Worker", names);
        Assert.DoesNotContain("Rejected Worker", names);
        Assert.Equal(
            new[] { 1, 2 },
            items.Select(x => x.Rank));
    }


    // =========================================================
    // 2. Closed guard (exact failure strings)
    // =========================================================

    [Fact]
    public async Task TopLow_OpenPeriod_FailsWithPinnedMessage()
    {
        AddPeriod(
            PastYear,
            Month,
            EvaluationPeriodStatus.Open);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter());

        Assert.False(result.Success);
        Assert.Equal(OpenPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task TopLow_FuturePeriod_FailsWithPinnedMessage()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var firstOfNextMonth =
            new DateOnly(today.Year, today.Month, 1)
                .AddMonths(1);

        AddPeriod(
            firstOfNextMonth.Year,
            firstOfNextMonth.Month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(
                    year: firstOfNextMonth.Year,
                    month: firstOfNextMonth.Month));

        Assert.False(result.Success);
        Assert.Equal(FuturePeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task TopLow_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetRankingAsync(
                RankingFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 3. Count boundaries (DefaultCount=5, MinCount=1,
    //    MaxCount=20)
    // =========================================================

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(null, 5)]
    public async Task TopLow_CountBoundaries_ReturnExpectedItemCount(
        int? count,
        int expected)
    {
        SeedApprovedRankingPool(20);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(count: count));

        Assert.True(result.Success, result.Message);

        var items = result.Data!;

        Assert.Equal(expected, items.Count);
        Assert.Equal(
            Enumerable.Range(1, expected),
            items.Select(x => x.Rank));
    }

    [Fact]
    public async Task TopLow_CountAboveMaximum_FailsWithPinnedMessage()
    {
        SeedClosedPeriod();

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(count: 21));

        Assert.False(result.Success);
        Assert.Equal(CountFailureMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task TopLow_CountOne_ReturnsTheSingleTopRankedWorker()
    {
        SeedApprovedRankingPool(20);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(count: 1));

        Assert.True(result.Success, result.Message);

        var item = Assert.Single(result.Data!);

        Assert.Equal("Worker 20", item.EmployeeName);
        Assert.Equal(1, item.Rank);
        Assert.Equal(30m, item.Score);
    }


    // =========================================================
    // 4. Averaging: Math.Round(Average, 2) for multiple rows,
    //    raw value for a single row
    // =========================================================

    [Fact]
    public async Task TopLow_Averaging_RoundsMultiEvaluationMean_SingleEvaluationAsIs()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var periodThree =
            AddPeriod(PastYear, 3, EvaluationPeriodStatus.Closed);

        var multiWorker =
            AddEmployee("Multi Eval Worker");

        AddEvaluation(
            periodOne,
            multiWorker,
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            periodTwo,
            multiWorker,
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            periodThree,
            multiWorker,
            EmployeeEvaluationStatus.Approved,
            71m);

        var singleWorker =
            AddEmployee("Single Eval Worker");

        AddEvaluation(
            periodOne,
            singleWorker,
            EmployeeEvaluationStatus.Approved,
            85.555m);

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(
                    period: EvaluationReportPeriod.Yearly,
                    month: null,
                    count: 5));

        Assert.True(result.Success, result.Message);

        var items = result.Data!;

        Assert.Equal(2, items.Count);

        Assert.Equal("Single Eval Worker", items[0].EmployeeName);
        Assert.Equal(85.555m, items[0].Score);
        Assert.Equal(1, items[0].Rank);

        Assert.Equal("Multi Eval Worker", items[1].EmployeeName);
        Assert.Equal(70.33m, items[1].Score);
        Assert.Equal(2, items[1].Rank);
    }


    // =========================================================
    // 5. Ordering + tie-breaks + strict rank
    // =========================================================

    [Fact]
    public async Task TopLow_TopOrdering_DescendingWithTieBreaks()
    {
        SeedOrderingFixture();

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(
                    type: EvaluationRankingType.Top,
                    count: 5));

        Assert.True(result.Success, result.Message);

        var items = result.Data!;

        Assert.Equal(
            new[] { "Alpha", "Bravo", "Echo", "Charlie", "Delta" },
            items.Select(x => x.EmployeeName));

        Assert.Equal(
            new[] { 90m, 90m, 80m, 70m, 70m },
            items.Select(x => x.Score));

        Assert.Equal(
            new[] { 1, 2, 3, 4, 5 },
            items.Select(x => x.Rank));
    }

    [Fact]
    public async Task TopLow_LowOrdering_AscendingWithTieBreaks()
    {
        SeedOrderingFixture();

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(
                    type: EvaluationRankingType.Low,
                    count: 5));

        Assert.True(result.Success, result.Message);

        var items = result.Data!;

        Assert.Equal(
            new[] { "Charlie", "Delta", "Echo", "Alpha", "Bravo" },
            items.Select(x => x.EmployeeName));

        Assert.Equal(
            new[] { 70m, 70m, 80m, 90m, 90m },
            items.Select(x => x.Score));

        Assert.Equal(
            new[] { 1, 2, 3, 4, 5 },
            items.Select(x => x.Rank));
    }

    [Fact]
    public async Task TopLow_EqualNamesAndScores_TieBreakByEmployeeIdAscending()
    {
        var period =
            SeedClosedPeriod();

        var twinOne =
            AddEmployee("Twin Worker");

        var twinTwo =
            AddEmployee("Twin Worker");

        AddEvaluation(
            period,
            twinOne,
            EmployeeEvaluationStatus.Approved,
            75m);

        AddEvaluation(
            period,
            twinTwo,
            EmployeeEvaluationStatus.Approved,
            75m);

        var lowerId =
            Math.Min(twinOne.Id, twinTwo.Id);

        var higherId =
            Math.Max(twinOne.Id, twinTwo.Id);

        var top =
            await _queries.GetRankingAsync(
                RankingFilter(type: EvaluationRankingType.Top));

        Assert.True(top.Success, top.Message);
        Assert.Equal(2, top.Data!.Count);
        Assert.Equal(lowerId, top.Data[0].EmployeeId);
        Assert.Equal(higherId, top.Data[1].EmployeeId);
        Assert.Equal(1, top.Data[0].Rank);
        Assert.Equal(2, top.Data[1].Rank);

        var low =
            await _queries.GetRankingAsync(
                RankingFilter(type: EvaluationRankingType.Low));

        Assert.True(low.Success, low.Message);
        Assert.Equal(2, low.Data!.Count);
        Assert.Equal(lowerId, low.Data[0].EmployeeId);
        Assert.Equal(higherId, low.Data[1].EmployeeId);
        Assert.Equal(1, low.Data[0].Rank);
        Assert.Equal(2, low.Data[1].Rank);
    }


    // =========================================================
    // 6. Empty valid scope -> Success with empty result
    // =========================================================

    [Fact]
    public async Task TopLow_EmptyScope_ReturnsSuccessWithEmptyResult()
    {
        SeedClosedPeriod();

        var result =
            await _queries.GetRankingAsync(
                RankingFilter());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }


    // =========================================================
    // 7. Unknown narrowing selector + null filter
    // =========================================================

    [Fact]
    public async Task TopLow_UnknownDepartmentId_FailsWithPinnedMessage()
    {
        SeedClosedPeriod();

        var result =
            await _queries.GetRankingAsync(
                RankingFilter(departmentId: 999999));

        Assert.False(result.Success);
        Assert.Equal("Department not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task TopLow_NullFilter_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetRankingAsync(null!);

        Assert.False(result.Success);
        Assert.Equal("Ranking filter is required.", result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 8. Authorization reflection pin
    // =========================================================

    [Fact]
    public void TopLowController_RouteAndRankingAuthorization_ArePinned()
    {
        var controllerType =
            typeof(EmployeeTopLowReportController);

        var route =
            controllerType.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Contains(
            "api/employee-evaluations/top-low",
            route!.Template,
            StringComparison.OrdinalIgnoreCase);

        var action =
            controllerType.GetMethod("GetRanking");

        Assert.NotNull(action);

        var authorize =
            action!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(
            "HR.EmployeeEvaluation.View",
            authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);

        var httpGet =
            action.GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal("ranking", httpGet!.Template);
    }
}
