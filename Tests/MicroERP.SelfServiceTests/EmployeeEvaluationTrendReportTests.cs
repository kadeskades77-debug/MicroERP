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

// =========================================================
// Performance Trends (Overview Group 4) - Phase B contract:
//   1. null filter -> "Report filter is required." (pinned);
//   2. T-specific RELAXED validation (design §8 §2.4): Monthly
//      WITHOUT Month SUCCEEDS (unlike Coverage/Department
//      Summary), Quarterly without Quarter and HalfYearly
//      without HalfYear succeed too - while invalid values
//      still fail with the SAME messages as ValidatePeriodFilter
//      (Month 13, Quarter 5, undefined period enum, year 0);
//   3. closed-periods-only guard (D2) still enforced directly:
//      missing scope / non-closed period / future period fail
//      with the pinned ReportScope messages, before any rows;
//   4. Approved-only membership (D1/Q3) across all five
//      statuses; a soft-deleted evaluation drops out;
//   5. population IsActive == true + global IsDeleted == false
//      with NO EmployeeStatus condition (D7/Q4): inactive and
//      soft-deleted employees drop out, OnLeave + IsActive true
//      stays in;
//   6. bucket mapping from Period.StartDate (design §8 §2.2):
//      Monthly -> each month; Quarterly -> 1/4/7/10;
//      HalfYearly -> 1/7; Yearly -> single bucket at month 1;
//   7. equal-weight cell math (Q5): per-employee means FIRST,
//      then the mean of those means - A(80,90) + B(60) =
//      72.50, NEVER the row-level 76.67; FinalRate derived
//      from the cell average (72.50 -> Good), never averaged
//      from per-row rates;
//   8. EvaluatedCount = Approved ROWS in the cell (coordinator
//      decision, Q5 count metric): an employee with 2 rows
//      increments the count by 2 while the equal-weight average
//      stays unaffected;
//   9. multi-template: one point per (bucket, TemplateId),
//      never blended (D6/Q6.4);
//  10. a truthful 0 stays 0 (TotalScore 0 -> AverageScore 0m);
//  11. template labels: soft-deleted template -> name +
//      " (Deleted)" suffix AND TemplateIsDeleted = true; normal
//      -> no suffix, false; unresolvable id -> null name, false;
//  12. ordering: bucket ascending (Year, Month) then TemplateId
//      ASC;
//  13. empty scope (ZERO qualifying rows) -> Success with an EMPTY
//      list (never failure); a NON-empty scope expands the P5
//      grid: every in-scope bucket x every template series present
//      in scope, with zero-data cells included as null-metric
//      points (P5 Option A);
//  14. DepartmentId: a valid department narrows the rows, a
//      nonexistent id -> "Department not found.";
//  15. contract reflection: the filter DTO exposes exactly
//      {Year, Period, Month, Quarter, HalfYear, DepartmentId}
//      (no From/To, no Status, no TemplateId, no paging) and the
//      point DTO exactly the nine pinned fields.
//
// P5 RESOLVED (Option A, approved 2026-11-19): a bucket/template
// cell with zero Approved evaluations is INCLUDED with null
// metrics (AverageScore = null, FinalRate = null, EvaluatedCount =
// 0) - never fabricated 0, never omitted; a cell with rows keeps
// its computed metrics (a real computed 0 stays 0). Grid =
// in-scope buckets x templates present in scope (distinct
// TemplateIds with >= 1 qualifying row). A scope with ZERO rows
// is still Success with an empty list (the T universe is the
// evaluation rows - unlike Department Summary whose universe is
// the Departments table; design §8 §2.5 / §3.6).
//
// Harness: EF InMemory, Guid-unique store per test, the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs) reused -
// never redefined here. Test names carry the Tr_ prefix to avoid
// collisions with the parallel suites.
// =========================================================
public sealed class EmployeeEvaluationTrendReportTests : IDisposable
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

    public EmployeeEvaluationTrendReportTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-t-{Guid.NewGuid()}")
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
            AddUser("Trend Evaluator");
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
        Department? department = null,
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
            DepartmentId = (department ?? _department).Id,
            Status = status,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        // Audit rules force IsActive = true / IsDeleted = false on
        // insert, so apply the intended flags after the row exists
        // (pattern: EmployeeLookupEligibilityTests.cs:85-92).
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

    private EvaluationTemplate AddTemplate(
        string name,
        bool isDeleted = false)
    {
        var suffix =
            Guid.NewGuid().ToString("N")[..8];

        var template = new EvaluationTemplate
        {
            Name = $"{name}-{suffix}",
            Description = "Tr template",
        };

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        // Audit rules force IsDeleted = false on insert, so apply
        // the intended flag after the row exists (same pattern as
        // AddEmployee above).
        if (isDeleted)
        {
            template.IsDeleted = true;
            _context.SaveChanges();
        }

        return template;
    }

    private EmployeeEvaluation AddEvaluation(
        EvaluationPeriod period,
        Employee employee,
        EmployeeEvaluationStatus status,
        decimal totalScore = 85m,
        int templateId = 1)
    {
        var evaluation = new EmployeeEvaluation
        {
            EmployeeId = employee.Id,
            Employee = employee,
            EvaluatorId = _evaluatorId,
            PeriodId = period.Id,
            Period = period,
            TemplateId = templateId,
            TotalScore = totalScore,
            FinalRate = FinalRate.Good,
            Status = status,
        };

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }

    private static TrendReportFilterDto TrendFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null,
        int? departmentId = null)
    {
        return new TrendReportFilterDto
        {
            Year = year ?? PastYear,
            Period = period,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
            DepartmentId = departmentId,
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

    // Culture-safe expected month label: GetMonthName formats a
    // fixed 2026 date with the CURRENT thread culture, so the
    // expectation is built the same way here.
    private static string ExpectedMonthLabel(int month)
    {
        return $"{new DateTime(2026, month, 1).ToString("MMMM")} {PastYear}";
    }


    // =========================================================
    // 1. Null filter guard (pinned message, same as Coverage)
    // =========================================================

    [Fact]
    public async Task Tr_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetTrendAsync(null!);

        Assert.False(result.Success);
        Assert.Equal(
            "Report filter is required.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2. T-specific relaxed validation (design §8 §2.4)
    //    The three required sub-selector rules are dropped for
    //    Trend ONLY; every other rule keeps the pinned messages.
    // =========================================================

    [Fact]
    public async Task Tr_MonthlyWithoutMonth_SucceedsAndProducesBucket()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("March Worker"),
            EmployeeEvaluationStatus.Approved,
            80m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(PastYear, point.Year);
        Assert.Equal(Month, point.Month);
        Assert.Equal(80m, point.AverageScore);
    }

    [Fact]
    public async Task Tr_QuarterlyWithoutQuarter_SucceedsAndProducesBucket()
    {
        var period =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("February Worker"),
            EmployeeEvaluationStatus.Approved,
            70m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // February snaps to the Q1 bucket start month 1.
        Assert.Equal(1, point.Month);
        Assert.Equal($"Q1 {PastYear}", point.PeriodLabel);
        Assert.Equal(70m, point.AverageScore);
    }

    [Fact]
    public async Task Tr_HalfYearlyWithoutHalfYear_SucceedsAndProducesBucket()
    {
        var period =
            AddPeriod(PastYear, 9, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("September Worker"),
            EmployeeEvaluationStatus.Approved,
            90m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.HalfYearly,
                    month: null,
                    halfYear: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // September snaps to the H2 bucket start month 7.
        Assert.Equal(7, point.Month);
        Assert.Equal($"H2 {PastYear}", point.PeriodLabel);
        Assert.Equal(90m, point.AverageScore);
    }

    [Fact]
    public async Task Tr_MonthOutOfRange_FailsWithValidatePeriodFilterMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: 13));

        Assert.False(result.Success);
        Assert.Equal(
            "Month must be between 1 and 12.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_QuarterOutOfRange_FailsWithValidatePeriodFilterMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 5));

        Assert.False(result.Success);
        Assert.Equal(
            "Quarter must be between 1 and 4.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_HalfYearOutOfRange_FailsWithValidatePeriodFilterMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.HalfYearly,
                    month: null,
                    halfYear: 3));

        Assert.False(result.Success);
        Assert.Equal(
            "Half-year must be either 1 or 2.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_UndefinedPeriod_FailsWithValidatePeriodFilterMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: (EvaluationReportPeriod)99));

        Assert.False(result.Success);
        Assert.Equal(
            "Invalid evaluation report period.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_InvalidYear_FailsWithValidatePeriodFilterMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(year: 0));

        Assert.False(result.Success);
        Assert.Equal(
            "Year must be greater than zero.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_CrossSelectorRestriction_StillEnforced()
    {
        // The relaxed path keeps the byte-identical
        // "must be empty" rules of ValidatePeriodFilter.
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: 3,
                    quarter: null));

        Assert.False(result.Success);
        Assert.Equal(
            "Month must be empty for quarterly reports.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 3. Closed-periods-only guard (D2) - direct call, pinned
    //    messages fire before any row query
    // =========================================================

    [Fact]
    public async Task Tr_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Tr_NonClosedPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Tr_FutureClosedPeriod_FailsWithPinnedMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(year: year, month: month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 4. Approved-only membership (D1/Q3) - all five statuses
    // =========================================================

    [Fact]
    public async Task Tr_OnlyApprovedEvaluationsProducePoints()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft,
            40m);

        AddEvaluation(
            period,
            AddEmployee("In Progress Worker"),
            EmployeeEvaluationStatus.InProgress,
            45m);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker"),
            EmployeeEvaluationStatus.Submitted,
            48m);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker"),
            EmployeeEvaluationStatus.Rejected,
            55m);

        AddEvaluation(
            period,
            AddEmployee("Approved Worker"),
            EmployeeEvaluationStatus.Approved,
            60m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // Only the Approved row surfaces - 60, never a blend of
        // the five seeded scores.
        Assert.Equal(60m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
    }

    [Fact]
    public async Task Tr_SoftDeletedEvaluation_IsExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var evaluation =
            AddEvaluation(
                period,
                AddEmployee("Active Worker"),
                EmployeeEvaluationStatus.Approved,
                88m);

        evaluation.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);
        Assert.Empty(result.Data!);
    }


    // =========================================================
    // 5. Population eligibility (D7/Q4)
    // =========================================================

    [Fact]
    public async Task Tr_InactiveEmployee_IsExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker"),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Inactive Worker", isActive: false),
            EmployeeEvaluationStatus.Approved,
            95m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(80m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
    }

    [Fact]
    public async Task Tr_SoftDeletedEmployee_IsExcluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Deleted Worker", isDeleted: true),
            EmployeeEvaluationStatus.Approved,
            95m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task Tr_OnLeaveWithIsActiveTrue_IsIncluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee(
                "On Leave Worker",
                status: EmployeeStatus.OnLeave),
            EmployeeEvaluationStatus.Approved,
            75m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(75m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
    }


    // =========================================================
    // 6. Bucket mapping from Period.StartDate (design §8 §2.2)
    // =========================================================

    [Fact]
    public async Task Tr_MonthlyGranularity_BucketsEachMonth()
    {
        foreach (var month in new[] { 1, 2, 3 })
        {
            var period =
                AddPeriod(
                    PastYear,
                    month,
                    EvaluationPeriodStatus.Closed);

            AddEvaluation(
                period,
                AddEmployee($"Worker {month}"),
                EmployeeEvaluationStatus.Approved,
                70m);
        }

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: null));

        Assert.True(result.Success, result.Message);

        var points = result.Data!;

        Assert.Equal(3, points.Count);
        Assert.Equal(
            new[] { 1, 2, 3 },
            points.Select(p => p.Month).ToArray());
        Assert.Equal(
            new[]
            {
                ExpectedMonthLabel(1),
                ExpectedMonthLabel(2),
                ExpectedMonthLabel(3),
            },
            points.Select(p => p.PeriodLabel).ToArray());
    }

    [Fact]
    public async Task Tr_QuarterlyGranularity_BucketsAtMonths14710()
    {
        foreach (var month in new[] { 2, 5, 8, 11 })
        {
            var period =
                AddPeriod(
                    PastYear,
                    month,
                    EvaluationPeriodStatus.Closed);

            AddEvaluation(
                period,
                AddEmployee($"Q Worker {month}"),
                EmployeeEvaluationStatus.Approved,
                70m);
        }

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: null));

        Assert.True(result.Success, result.Message);

        var points = result.Data!;

        Assert.Equal(4, points.Count);
        Assert.Equal(
            new[] { 1, 4, 7, 10 },
            points.Select(p => p.Month).ToArray());
        Assert.Equal(
            new[] { "Q1", "Q2", "Q3", "Q4" },
            points.Select(p => p.PeriodLabel.Split(' ')[0]).ToArray());
    }

    [Fact]
    public async Task Tr_HalfYearlyGranularity_BucketsAtMonths1And7()
    {
        foreach (var month in new[] { 3, 9 })
        {
            var period =
                AddPeriod(
                    PastYear,
                    month,
                    EvaluationPeriodStatus.Closed);

            AddEvaluation(
                period,
                AddEmployee($"H Worker {month}"),
                EmployeeEvaluationStatus.Approved,
                70m);
        }

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.HalfYearly,
                    month: null,
                    halfYear: null));

        Assert.True(result.Success, result.Message);

        var points = result.Data!;

        Assert.Equal(2, points.Count);
        Assert.Equal(
            new[] { 1, 7 },
            points.Select(p => p.Month).ToArray());
        Assert.Equal(
            new[] { "H1", "H2" },
            points.Select(p => p.PeriodLabel.Split(' ')[0]).ToArray());
    }

    [Fact]
    public async Task Tr_YearlyGranularity_SingleBucketAtMonth1()
    {
        var june =
            AddPeriod(PastYear, 6, EvaluationPeriodStatus.Closed);

        var december =
            AddPeriod(PastYear, 12, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            june,
            AddEmployee("June Worker"),
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            december,
            AddEmployee("December Worker"),
            EmployeeEvaluationStatus.Approved,
            80m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Yearly,
                    month: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // Both periods collapse into the single year bucket.
        Assert.Equal(1, point.Month);
        Assert.Equal(PastYear.ToString(), point.PeriodLabel);
        Assert.Equal(2, point.EvaluatedCount);
        Assert.Equal(75m, point.AverageScore);
    }

    [Fact]
    public async Task Tr_MonthlyWithMonth_NarrowsToOneBucket()
    {
        foreach (var month in new[] { 1, 2, 3 })
        {
            var period =
                AddPeriod(
                    PastYear,
                    month,
                    EvaluationPeriodStatus.Closed);

            AddEvaluation(
                period,
                AddEmployee($"Narrow Worker {month}"),
                EmployeeEvaluationStatus.Approved,
                70m);
        }

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: 2));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(2, point.Month);
        Assert.Equal(70m, point.AverageScore);
    }

    [Fact]
    public async Task Tr_QuarterlyWithQuarter_NarrowsToThatQuarterOnly()
    {
        var january =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var april =
            AddPeriod(PastYear, 4, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            january,
            AddEmployee("January Worker"),
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            april,
            AddEmployee("April Worker"),
            EmployeeEvaluationStatus.Approved,
            90m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // April (Q2) is outside the requested quarter.
        Assert.Equal(1, point.Month);
        Assert.Equal(70m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
    }


    // =========================================================
    // 7 + 8. Equal-weight cell math (Q5) and the row-count
    //         EvaluatedCount metric (coordinator decision)
    // =========================================================

    private (EvaluationPeriod January, EvaluationPeriod February)
        SeedEqualWeightQuarter()
    {
        var january =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var february =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var alice = AddEmployee("Alice");
        var bob = AddEmployee("Bob");

        // Alice evaluated in both periods of the Q1 cell.
        AddEvaluation(
            january,
            alice,
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            february,
            alice,
            EmployeeEvaluationStatus.Approved,
            90m);

        // Bob evaluated once.
        AddEvaluation(
            january,
            bob,
            EmployeeEvaluationStatus.Approved,
            60m);

        return (january, february);
    }

    [Fact]
    public async Task Tr_EqualWeightCellMath_UsesEmployeeMeansFirst()
    {
        SeedEqualWeightQuarter();

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // A(80,90) -> 85; B(60) -> 60; mean of means = 72.50.
        // The raw row average would be 76.67 - never that.
        Assert.Equal(72.50m, point.AverageScore);
        Assert.NotEqual(76.67m, point.AverageScore);

        // FinalRate derived from the CELL average (72.50 < 80 ->
        // Good), not averaged from the per-row rates.
        Assert.Equal(FinalRate.Good, point.FinalRate);
    }

    [Fact]
    public async Task Tr_EvaluatedCount_CountsRowsWhileAverageStaysEqualWeight()
    {
        SeedEqualWeightQuarter();

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: null));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // 3 Approved ROWS in the cell (Alice x2 + Bob x1), but
        // the employee mean runs first so the average is still
        // 72.50 - the extra row never double-weights Alice.
        Assert.Equal(3, point.EvaluatedCount);
        Assert.Equal(72.50m, point.AverageScore);
    }


    // =========================================================
    // 9. Multi-template separation (D6/Q6.4)
    // =========================================================

    [Fact]
    public async Task Tr_MultipleTemplates_ProduceSeparatePointsPerBucket()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var templateOne = AddTemplate("Alpha");
        var templateTwo = AddTemplate("Beta");

        AddEvaluation(
            period,
            AddEmployee("Alpha Worker"),
            EmployeeEvaluationStatus.Approved,
            90m,
            templateOne.Id);

        AddEvaluation(
            period,
            AddEmployee("Beta Worker"),
            EmployeeEvaluationStatus.Approved,
            60m,
            templateTwo.Id);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var points = result.Data!;

        Assert.Equal(2, points.Count);
        Assert.Equal(
            new[] { templateOne.Id, templateTwo.Id },
            points.Select(p => p.TemplateId).ToArray());

        // Never blended: no 75 (the cross-template average).
        Assert.Equal(
            new decimal?[] { 90m, 60m },
            points.Select(p => p.AverageScore).ToArray());
        Assert.DoesNotContain(
            points,
            p => p.AverageScore == 75m);
    }


    // =========================================================
    // 10. A truthful 0 stays 0 (Q6.5 - never converted to null)
    // =========================================================

    [Fact]
    public async Task Tr_ZeroScore_StaysZero()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Zero Worker"),
            EmployeeEvaluationStatus.Approved,
            0m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(0m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
        Assert.Equal(FinalRate.Poor, point.FinalRate);
    }


    // =========================================================
    // 11. Template labels (E4 / PV9)
    // =========================================================

    [Fact]
    public async Task Tr_DeletedTemplate_LabelHasSuffixAndFlag()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Legacy Metrics", isDeleted: true);

        AddEvaluation(
            period,
            AddEmployee("Legacy Worker"),
            EmployeeEvaluationStatus.Approved,
            90m,
            template.Id);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        // Scores stay (grouping is on the TemplateId column) and
        // the label carries the visible deleted indicator.
        Assert.Equal(90m, point.AverageScore);
        Assert.Equal(
            template.Name + " (Deleted)",
            point.TemplateName);
        Assert.True(point.TemplateIsDeleted);
    }

    [Fact]
    public async Task Tr_NormalTemplate_LabelHasNoSuffixAndFlagFalse()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Current Metrics");

        AddEvaluation(
            period,
            AddEmployee("Current Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            template.Id);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(template.Name, point.TemplateName);
        Assert.False(point.TemplateIsDeleted);
        Assert.DoesNotContain(
            "(Deleted)",
            point.TemplateName!);
    }

    [Fact]
    public async Task Tr_UnresolvableTemplate_NameIsNullAndFlagFalse()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Orphan Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            templateId: 999999);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(999999, point.TemplateId);
        Assert.Null(point.TemplateName);
        Assert.False(point.TemplateIsDeleted);
    }


    // =========================================================
    // 12. Ordering: bucket ascending (Year, Month), then
    //     TemplateId ASC - seeding order is deliberately
    //     reversed so an unordered implementation would fail
    // =========================================================

    [Fact]
    public async Task Tr_Ordering_BucketAscThenTemplateIdAsc()
    {
        var january =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var march =
            AddPeriod(PastYear, 3, EvaluationPeriodStatus.Closed);

        var templateOne = AddTemplate("Ordered One");
        var templateTwo = AddTemplate("Ordered Two");

        // Seeded in reverse of the expected output order.
        AddEvaluation(
            march,
            AddEmployee("March Two Worker"),
            EmployeeEvaluationStatus.Approved,
            70m,
            templateTwo.Id);

        AddEvaluation(
            january,
            AddEmployee("January Two Worker"),
            EmployeeEvaluationStatus.Approved,
            70m,
            templateTwo.Id);

        AddEvaluation(
            january,
            AddEmployee("January One Worker"),
            EmployeeEvaluationStatus.Approved,
            70m,
            templateOne.Id);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: null));

        Assert.True(result.Success, result.Message);

        var ordered =
            result.Data!
                .Select(p => (p.Month, p.TemplateId))
                .ToList();

        // P5 grid: templateOne has no March row -> the (3,
        // templateOne) cell is still present as a null-metric
        // point, slotted before (3, templateTwo) by TemplateId ASC.
        Assert.Equal(
            new List<(int Month, int TemplateId)>
            {
                (1, templateOne.Id),
                (1, templateTwo.Id),
                (3, templateOne.Id),
                (3, templateTwo.Id),
            },
            ordered);

        var nullCell =
            result.Data!.Single(
                p => p.Month == 3 &&
                     p.TemplateId == templateOne.Id);

        Assert.Equal(0, nullCell.EvaluatedCount);
        Assert.Null(nullCell.AverageScore);
        Assert.Null(nullCell.FinalRate);
    }


    // =========================================================
    // 13. Empty scope (ZERO qualifying rows) -> Success with an
    //     EMPTY list; a non-empty scope with a data-less bucket
    //     yields a null-metric P5 point instead (see item 13 in
    //     the class header)
    // =========================================================

    [Fact]
    public async Task Tr_EmptyScope_ReturnsSuccessWithEmptyList()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }


    // =========================================================
    // 13b. P5 Option A - zero-data cell inside a non-empty scope
    // =========================================================

    [Fact]
    public async Task Tr_ZeroEvaluationCell_IsIncludedWithNullMetrics()
    {
        var march =
            AddPeriod(PastYear, 3, EvaluationPeriodStatus.Closed);

        // April exists as a closed period but carries no
        // evaluations at all.
        AddPeriod(PastYear, 4, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Grid Template");

        AddEvaluation(
            march,
            AddEmployee("March Worker"),
            EmployeeEvaluationStatus.Approved,
            80m,
            template.Id);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(month: null));

        Assert.True(result.Success, result.Message);

        var points = result.Data!;

        Assert.Equal(2, points.Count);
        Assert.Equal(
            new[] { 3, 4 },
            points.Select(p => p.Month).ToArray());

        var marchPoint = points[0];

        Assert.Equal(80m, marchPoint.AverageScore);
        Assert.Equal(1, marchPoint.EvaluatedCount);
        Assert.Equal(FinalRate.VeryGood, marchPoint.FinalRate);

        // The data-less April bucket is INCLUDED with null
        // metrics - never omitted, never fabricated 0.
        var aprilPoint = points[1];

        Assert.Equal(4, aprilPoint.Month);
        Assert.Equal(template.Id, aprilPoint.TemplateId);
        Assert.Equal(template.Name, aprilPoint.TemplateName);
        Assert.Equal(0, aprilPoint.EvaluatedCount);
        Assert.Null(aprilPoint.AverageScore);
        Assert.Null(aprilPoint.FinalRate);
    }


    // =========================================================
    // 14. DepartmentId filter
    // =========================================================

    [Fact]
    public async Task Tr_DepartmentId_ValidDepartment_NarrowsRows()
    {
        var sales =
            AddDepartment("Sales");

        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Engineering Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Sales Worker", sales),
            EmployeeEvaluationStatus.Approved,
            60m);

        var result =
            await _queries.GetTrendAsync(
                TrendFilter(departmentId: _department.Id));

        Assert.True(result.Success, result.Message);

        var point = Assert.Single(result.Data!);

        Assert.Equal(80m, point.AverageScore);
        Assert.Equal(1, point.EvaluatedCount);
    }

    [Fact]
    public async Task Tr_DepartmentId_Nonexistent_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetTrendAsync(
                TrendFilter(departmentId: 999999999));

        Assert.False(result.Success);
        Assert.Equal(
            "Department not found.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 15. Contract reflection - exact DTO shapes
    // =========================================================

    [Fact]
    public void Tr_FilterDto_ExposesExactlyThePinnedShape()
    {
        var names =
            typeof(TrendReportFilterDto)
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
                "DepartmentId",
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
                n.Contains("Status", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("TemplateId", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Size", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Index", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(TrendReportFilterDto)
                .GetProperty(nameof(TrendReportFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(TrendReportFilterDto)
                .GetProperty(nameof(TrendReportFilterDto.Period))!
                .PropertyType);

        Assert.All(
            new[]
            {
                nameof(TrendReportFilterDto.Month),
                nameof(TrendReportFilterDto.Quarter),
                nameof(TrendReportFilterDto.HalfYear),
                nameof(TrendReportFilterDto.DepartmentId),
            },
            name =>
                Assert.Equal(
                    typeof(int?),
                    typeof(TrendReportFilterDto)
                        .GetProperty(name)!
                        .PropertyType));

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new TrendReportFilterDto().Period);
    }

    [Fact]
    public void Tr_TrendPointDto_ExposesExactlyThePinnedShape()
    {
        var properties =
            typeof(TrendPointDto)
                .GetProperties();

        var expected =
            new[]
            {
                nameof(TrendPointDto.Year),
                nameof(TrendPointDto.Month),
                nameof(TrendPointDto.PeriodLabel),
                nameof(TrendPointDto.TemplateId),
                nameof(TrendPointDto.TemplateName),
                nameof(TrendPointDto.TemplateIsDeleted),
                nameof(TrendPointDto.AverageScore),
                nameof(TrendPointDto.EvaluatedCount),
                nameof(TrendPointDto.FinalRate),
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            properties
                .Select(p => p.Name)
                .OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.Year))
                .PropertyType);

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.Month))
                .PropertyType);

        Assert.Equal(
            typeof(string),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.PeriodLabel))
                .PropertyType);

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.TemplateId))
                .PropertyType);

        Assert.Equal(
            typeof(string),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.TemplateName))
                .PropertyType);

        Assert.Equal(
            typeof(bool),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.TemplateIsDeleted))
                .PropertyType);

        Assert.Equal(
            typeof(decimal?),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.AverageScore))
                .PropertyType);

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.EvaluatedCount))
                .PropertyType);

        Assert.Equal(
            typeof(FinalRate?),
            properties.Single(
                p => p.Name == nameof(TrendPointDto.FinalRate))
            .PropertyType);
    }


    // =========================================================
    // 16. EF -> SQL translation guard (inspection only, no
    //     connection): inline replication of the Trend period +
    //     row materialization shapes - design §8 §2.8 item 11
    //     (gap F4/R7, risk R12). The aggregation itself runs in
    //     memory and is never part of the EF expression tree.
    // =========================================================

    [Fact]
    public void TrendQueryShape_TranslatesToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to
        // translate the expression tree; no connection to any
        // database is opened. This guards the production shapes
        // (month/year period projection + Approved filter +
        // captured periodIds + EXISTS over the eligible-employee
        // population, with the optional department narrowing)
        // against EF translation errors the InMemory provider
        // cannot detect (design R12).
        var sqlServerOptions =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(
                    "Server=(localdb)\\mssqllocaldb;" +
                    "Database=unused_translation_check;" +
                    "Trusted_Connection=True;TrustServerCertificate=True;")
                .Options;

        using var relationalContext =
            new ApplicationDbContext(sqlServerOptions);

        var months = new List<int> { 1, 4, 7, 10 };
        const int year = 2026;

        var periodsQuery =
            relationalContext.EvaluationPeriods
                .Where(p =>
                    months.Contains(p.StartDate.Month))
                .Where(p =>
                    p.StartDate.Year == year)
                .OrderBy(p =>
                    p.StartDate)
                .Select(p => new
                {
                    p.Id,
                    p.StartDate
                });

        var periodsSql =
            periodsQuery.ToQueryString();

        Assert.Contains(
            "EvaluationPeriods",
            periodsSql,
            StringComparison.Ordinal);

        var periodIds = new List<int> { 1, 2 };

        var eligibleEmployeesQuery =
            relationalContext.Employees
                .AsNoTracking()
                .Where(e => e.IsActive);

        const int departmentId = 7;

        eligibleEmployeesQuery =
            eligibleEmployeesQuery
                .Where(e =>
                    e.DepartmentId == departmentId);

        var rowsQuery =
            relationalContext.EmployeeEvaluations
                .AsNoTracking()
                .Where(x =>
                    x.Status ==
                    EmployeeEvaluationStatus.Approved)
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployeesQuery.Any(e =>
                        e.Id == x.EmployeeId))
                .Select(x => new
                {
                    x.PeriodId,
                    x.TemplateId,
                    x.EmployeeId,
                    x.TotalScore
                });

        var rowsSql =
            rowsQuery.ToQueryString();

        Assert.Contains(
            "EmployeeEvaluations",
            rowsSql,
            StringComparison.Ordinal);
    }
}
