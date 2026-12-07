using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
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

public sealed class EmployeeEvaluationOverviewDistributionTests : IDisposable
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

    private readonly Department _department;

    private readonly string _evaluatorId;

    private readonly int _templateId;

    public EmployeeEvaluationOverviewDistributionTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-overview-distribution-{Guid.NewGuid()}")
                .Options;

        _context =
            new ApplicationDbContext(
                options,
                new FakeCurrentUser());

        _queries =
            new EmployeeEvaluationQueries(
                _context,
                new EvaluationCalculationService());

        _department =
            AddDepartment("Engineering");

        _evaluatorId =
            AddUser("Distribution Evaluator");

        _templateId =
            AddTemplate();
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

    private int AddTemplate()
    {
        var template = new EvaluationTemplate
        {
            Name = "Template " + Guid.NewGuid().ToString("N")[..8],
        };

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        return template.Id;
    }

    private Employee AddEmployee(
        string fullName,
        bool isActive = true,
        bool isDeleted = false,
        EmployeeStatus status = EmployeeStatus.Active)
    {
        var userId =
            AddUser(fullName);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(PastYear - 1, 6, 1),
            UserId = userId,
            DepartmentId = _department.Id,
            Status = status,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        if (!isActive || isDeleted)
        {
            employee.IsActive = isActive;
            employee.IsDeleted = isDeleted;
            _context.SaveChanges();
        }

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
        decimal totalScore = 85m,
        FinalRate finalRate = FinalRate.Good,
        int? templateId = null)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            Employee = employee,
            EvaluatorId = _evaluatorId,
            PeriodId = period.Id,
            Period = period,
            TemplateId = templateId ?? _templateId,
            TotalScore = totalScore,
            FinalRate = finalRate,
            Status = status,
        };

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }

    private static OverviewDistributionFilterDto DistributionFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null,
        int? templateId = null)
    {
        return new OverviewDistributionFilterDto
        {
            Year = year ?? PastYear,
            Period = period,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
            TemplateId = templateId,
        };
    }

    private static (int Year, int Month) NextMonthScope()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var firstOfNextMonth =
            new DateOnly(today.Year, today.Month, 1)
                .AddMonths(1);

        return (firstOfNextMonth.Year, firstOfNextMonth.Month);
    }


    // =========================================================
    // 1. Counts per level + sum invariant
    // =========================================================

    [Fact]
    public async Task Distribution_CountsPerLevel_SumEqualsInScopeRowCount()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Poor Worker"),
            EmployeeEvaluationStatus.Approved,
            40m,
            FinalRate.Poor);

        AddEvaluation(
            period,
            AddEmployee("Acceptable Worker"),
            EmployeeEvaluationStatus.Approved,
            65m,
            FinalRate.Acceptable);

        AddEvaluation(
            period,
            AddEmployee("Good Worker One"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Good Worker Two"),
            EmployeeEvaluationStatus.Approved,
            78m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("VeryGood Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            FinalRate.VeryGood);

        AddEvaluation(
            period,
            AddEmployee("Excellent Worker"),
            EmployeeEvaluationStatus.Approved,
            95m,
            FinalRate.Excellent);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft,
            30m,
            FinalRate.Poor);

        AddEvaluation(
            period,
            AddEmployee("Inactive Worker", isActive: false),
            EmployeeEvaluationStatus.Approved,
            99m,
            FinalRate.Excellent);

        var expectedInScopeRows = 6;

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(5, buckets.Count);
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Poor).Count);
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Acceptable).Count);
        Assert.Equal(2, buckets.Single(b => b.FinalRate == FinalRate.Good).Count);
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.VeryGood).Count);
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);

        Assert.Equal(
            expectedInScopeRows,
            buckets.Sum(b => b.Count));

        Assert.Equal(
            Math.Round(100m * 1 / expectedInScopeRows, 2),
            buckets.Single(b => b.FinalRate == FinalRate.Poor).Share);

        Assert.Equal(
            Math.Round(100m * 2 / expectedInScopeRows, 2),
            buckets.Single(b => b.FinalRate == FinalRate.Good).Share);
    }


    // =========================================================
    // 2. Independent share rounding (P6): 1/3 -> 33.33,
    //    2/3 -> 66.67, three singletons -> 99.99 (never forced
    //    to sum to 100)
    // =========================================================

    [Fact]
    public async Task Distribution_ShareRounding_OneThirdAndTwoThirds()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Poor Worker"),
            EmployeeEvaluationStatus.Approved,
            40m,
            FinalRate.Poor);

        AddEvaluation(
            period,
            AddEmployee("Good Worker One"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Good Worker Two"),
            EmployeeEvaluationStatus.Approved,
            77m,
            FinalRate.Good);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(33.33m, buckets.Single(b => b.FinalRate == FinalRate.Poor).Share);
        Assert.Equal(66.67m, buckets.Single(b => b.FinalRate == FinalRate.Good).Share);
        Assert.Equal(0.00m, buckets.Single(b => b.FinalRate == FinalRate.Acceptable).Share);
        Assert.Equal(0.00m, buckets.Single(b => b.FinalRate == FinalRate.VeryGood).Share);
        Assert.Equal(0.00m, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Share);
    }

    [Fact]
    public async Task Distribution_ShareRounding_ThreeSingletonsSumTo99_99_NeverForcedTo100()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Poor Worker"),
            EmployeeEvaluationStatus.Approved,
            40m,
            FinalRate.Poor);

        AddEvaluation(
            period,
            AddEmployee("Good Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Excellent Worker"),
            EmployeeEvaluationStatus.Approved,
            95m,
            FinalRate.Excellent);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(33.33m, buckets.Single(b => b.FinalRate == FinalRate.Poor).Share);
        Assert.Equal(33.33m, buckets.Single(b => b.FinalRate == FinalRate.Good).Share);
        Assert.Equal(33.33m, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Share);
        Assert.Equal(0.00m, buckets.Single(b => b.FinalRate == FinalRate.Acceptable).Share);
        Assert.Equal(0.00m, buckets.Single(b => b.FinalRate == FinalRate.VeryGood).Share);

        var shareSum =
            buckets.Sum(b => b.Share!.Value);

        Assert.Equal(99.99m, shareSum);
        Assert.NotEqual(100m, shareSum);
    }


    // =========================================================
    // 3. Stored FinalRate is honored - never re-derived from
    //    TotalScore
    // =========================================================

    [Fact]
    public async Task Distribution_StoredFinalRate_IsCountedAsStored_NeverReDerived()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Disagreeing Worker"),
            EmployeeEvaluationStatus.Approved,
            95.00m,
            FinalRate.Poor);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Poor).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);
        Assert.Equal(100m, buckets.Single(b => b.FinalRate == FinalRate.Poor).Share);
        Assert.Equal(1, buckets.Sum(b => b.Count));
    }


    // =========================================================
    // 4. Approved-only (D1/Q3)
    // =========================================================

    [Fact]
    public async Task Distribution_OnlyApprovedEvaluationsAreCounted()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft,
            95m,
            FinalRate.Excellent);

        AddEvaluation(
            period,
            AddEmployee("In Progress Worker"),
            EmployeeEvaluationStatus.InProgress,
            85m,
            FinalRate.VeryGood);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker"),
            EmployeeEvaluationStatus.Submitted,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker"),
            EmployeeEvaluationStatus.Rejected,
            40m,
            FinalRate.Poor);

        AddEvaluation(
            period,
            AddEmployee("Approved Worker"),
            EmployeeEvaluationStatus.Approved,
            65m,
            FinalRate.Acceptable);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(1, buckets.Sum(b => b.Count));
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Acceptable).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Poor).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Good).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.VeryGood).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);
    }


    // =========================================================
    // 5. Population (D7/Q4): IsActive == true + global
    //    IsDeleted == false
    // =========================================================

    [Fact]
    public async Task Distribution_InactiveEmployeeRows_AreExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Inactive Worker", isActive: false),
            EmployeeEvaluationStatus.Approved,
            95m,
            FinalRate.Excellent);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(1, buckets.Sum(b => b.Count));
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Good).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);
    }

    [Fact]
    public async Task Distribution_SoftDeletedEmployeeRows_AreExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        AddEvaluation(
            period,
            AddEmployee("Deleted Worker", isDeleted: true),
            EmployeeEvaluationStatus.Approved,
            40m,
            FinalRate.Poor);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(1, buckets.Sum(b => b.Count));
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Good).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Poor).Count);
    }

    [Fact]
    public async Task Distribution_SoftDeletedEvaluation_IsExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        var deletedEvaluation =
            AddEvaluation(
                period,
                AddEmployee("Second Worker"),
                EmployeeEvaluationStatus.Approved,
                95m,
                FinalRate.Excellent);

        deletedEvaluation.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(1, buckets.Sum(b => b.Count));
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);
    }


    // =========================================================
    // 6. Closed-scope guard (exact ReportScope strings)
    // =========================================================

    [Fact]
    public async Task Distribution_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Distribution_NonClosedPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Distribution_FutureClosedPeriod_FailsWithPinnedMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter(year, month: month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 7. Empty scope -> Success with an empty list (0 buckets)
    // =========================================================

    [Fact]
    public async Task Distribution_EmptyScope_ReturnsSuccessWithEmptyList()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee("No Evaluations Worker");

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
        Assert.Equal(0, result.Data!.Count);
    }


    // =========================================================
    // 8. Five buckets in FinalRate enum declaration order
    // =========================================================

    [Fact]
    public async Task Distribution_ReturnsFiveBucketsInEnumDeclarationOrder()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Single Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            FinalRate.Good);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter());

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        var expectedOrder = new[]
        {
            FinalRate.Poor,
            FinalRate.Acceptable,
            FinalRate.Good,
            FinalRate.VeryGood,
            FinalRate.Excellent,
        };

        Assert.Equal(5, buckets.Count);

        Assert.Equal(
            expectedOrder,
            buckets.Select(b => b.FinalRate));

        Assert.All(
            buckets,
            b => Assert.NotNull(b.Share));

        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Good).Count);

        Assert.Equal(
            0,
            buckets
                .Where(b => b.FinalRate != FinalRate.Good)
                .Sum(b => b.Count));
    }


    // =========================================================
    // 9. D5 contract: no From/To/Date-style properties
    // =========================================================

    [Fact]
    public void DistributionFilterDto_D5_NoFromToDateProperties()
    {
        var names =
            typeof(OverviewDistributionFilterDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        var expected =
            new[]
            {
                "Year",
                "Period",
                "Month",
                "Quarter",
                "HalfYear",
                "TemplateId",
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            names.OrderBy(x => x, StringComparer.Ordinal));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("From", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("To", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Date", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Status", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Department", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(OverviewDistributionFilterDto)
                .GetProperty(nameof(OverviewDistributionFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(OverviewDistributionFilterDto)
                .GetProperty(nameof(OverviewDistributionFilterDto.Period))!
                .PropertyType);

        Assert.Equal(
            typeof(int?),
            typeof(OverviewDistributionFilterDto)
                .GetProperty(nameof(OverviewDistributionFilterDto.TemplateId))!
                .PropertyType);

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new OverviewDistributionFilterDto().Period);
    }


    // =========================================================
    // 10. Narrowing selector existence + null filter
    // =========================================================

    [Fact]
    public async Task Distribution_UnknownTemplateId_FailsWithPinnedMessage()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter(templateId: 999999));

        Assert.False(result.Success);
        Assert.Equal("Template not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Distribution_ValidTemplateId_NarrowsRowsToThatTemplate()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var otherTemplateId =
            AddTemplate();

        AddEvaluation(
            period,
            AddEmployee("Template One Worker"),
            EmployeeEvaluationStatus.Approved,
            95m,
            FinalRate.Excellent,
            templateId: _templateId);

        AddEvaluation(
            period,
            AddEmployee("Template Two Worker"),
            EmployeeEvaluationStatus.Approved,
            40m,
            FinalRate.Poor,
            templateId: otherTemplateId);

        var result =
            await _queries.GetOverviewDistributionAsync(
                DistributionFilter(templateId: _templateId));

        Assert.True(result.Success, result.Message);

        var buckets = result.Data!;

        Assert.Equal(5, buckets.Count);
        Assert.Equal(1, buckets.Sum(b => b.Count));
        Assert.Equal(1, buckets.Single(b => b.FinalRate == FinalRate.Excellent).Count);
        Assert.Equal(0, buckets.Single(b => b.FinalRate == FinalRate.Poor).Count);
    }

    [Fact]
    public async Task Distribution_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetOverviewDistributionAsync(null!);

        Assert.False(result.Success);
        Assert.Equal("Report filter is required.", result.Message);
        Assert.Null(result.Data);
    }
}
