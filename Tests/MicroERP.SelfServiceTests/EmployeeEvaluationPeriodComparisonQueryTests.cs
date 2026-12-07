using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Period Comparison (Overview Group 4) - PC contract tests:
//   1. null filter -> "Report filter is required." (pinned);
//   2. closed-scope guard failure messages fire for the CURRENT
//      bucket only (missing / non-closed / future scope, plus
//      the ValidatePeriodFilter month range) - the previous side
//      NEVER guard-fails: an open or missing immediately
//      preceding period yields the latest earlier closed period
//      (PC-Q3 + decision B) or success with previousPeriod =
//      null (PC-Q2);
//   3. previous-period derivation incl. the year boundary
//      (January of the run year -> December of the previous
//      year) and the fallback over an open immediately preceding
//      period; the backward search is never calendar-year
//      restricted;
//   4. Approved-only population (D1/Q3) on BOTH sides: a
//      Submitted row never appears in a count or average, and an
//      inactive employee is out of the population (D7/Q4);
//   5. no eligible previous -> SUCCESS, top previousPeriod =
//      null, template previousPeriod = null, comparison = null,
//      no deltas anywhere (PC-Q2);
//   6. nested structure pins (R1/R2/R4): label/startDate exist
//      ONLY on the top-level period metadata objects, template
//      sides expose ONLY average/count, and the whole DTO graph
//      contains NO previousCount property (reflection);
//   7. delta sign Current - Previous (T3): positive and negative
//      cases; both deltas are computed from the DISPLAYED
//      rounded averages and rounded 2 dp;
//   8. window eligibility (section 4.3): incomplete periods are
//      excluded (missing month of a quarter; truncated month
//      row) and overlapping periods are excluded as a defensive
//      rule - the search then continues to the latest eligible
//      earlier closed bucket;
//   9. rounding (2026-11-21): the .005 employee mean rounds
//      banker's (ToEven) first, the template average is the
//      equal-weight mean of those already-rounded means rounded
//      again 2 dp, and the deltas come from the displayed values;
//  10. empty side -> null nested object (never a fabricated 0)
//      while a truthful computed 0 stays 0 (Q6.5);
//  11. DeltaPercent is null when the previous average is 0 (never
//      divide by zero) or when the previous side is absent - the
//      decimal math can never yield NaN/Infinity;
//  12. per-template grouping with NO cross-template aggregate
//      (PC-Q1): templates[] = union of both sides, exactly one
//      entry per TemplateId, TemplateId ascending (R3/E), a
//      non-shared template gets comparison = null (PC-Q4);
//  13. template metadata: a soft-deleted template keeps its
//      ORIGINAL name with templateIsDeleted = true (E4/PV9), an
//      unresolvable id yields null name + false;
//  14. filter contract (D5/section 4.4): exactly
//      Year/Period/Month/Quarter/HalfYear - no From/To, no
//      Status, no TemplateId, no DepartmentId, no paging.
//
// The previous bucket is chosen by the eligibility walk in
// EmployeeEvaluationQueries.PeriodComparison.cs (closed + fully
// covered window + non-overlapping + strictly earlier + same
// type), so every "no previous" case here is a success, never a
// Result.Failure.
//
// Harness: EF InMemory, Guid-unique store per test, the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs) reused -
// never redefined here. Test names carry the Pc_ prefix to avoid
// collisions with the parallel suites. Dates are derived from
// DateTime.Today (the current bucket is always a started, closed
// past month/quarter so the future-period guard never fires by
// accident).
// =========================================================
public sealed class EmployeeEvaluationPeriodComparisonQueryTests : IDisposable
{
    private const string MissingPeriodMessage =
        "No evaluation period exists for the requested scope. Only closed evaluation periods are available for reports.";

    private const string NotClosedMessage =
        "The requested scope includes an evaluation period that is not closed. Only closed evaluation periods are available for reports.";

    private const string FutureMessage =
        "Future evaluation periods cannot be used for reports.";

    private const string NullFilterMessage =
        "Report filter is required.";

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    private readonly Department _department;

    private readonly string _evaluatorId;

    public EmployeeEvaluationPeriodComparisonQueryTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-pc-{Guid.NewGuid()}")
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
            AddUser("Period Comparison Evaluator");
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
            HireDate = new DateTime(DateTime.Today.Year - 2, 6, 1),
            UserId = userId,
            DepartmentId = _department.Id,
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
        EvaluationPeriodStatus status,
        DateOnly? endDate = null)
    {
        var period = new EvaluationPeriod
        {
            Name = $"Period {year}-{month:00}",

            StartDate = new DateOnly(year, month, 1),

            EndDate = endDate ?? new DateOnly(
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
            Description = "Pc template",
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

    // =========================================================
    // Date scopes
    // The current bucket is the LAST month (always started, so
    // the closed-scope guard's future-period rule never fires by
    // accident); MonthBefore crosses the year boundary.
    // =========================================================

    private static (int Year, int Month) LastMonthScope()
    {
        var firstOfThisMonth =
            new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);

        var firstOfLastMonth =
            firstOfThisMonth.AddMonths(-1);

        return (firstOfLastMonth.Year, firstOfLastMonth.Month);
    }

    private static (int Year, int Month) MonthBefore(
        int year,
        int month)
    {
        return month == 1
            ? (year - 1, 12)
            : (year, month - 1);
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
    // fixed date with the CURRENT thread culture, so the
    // expectation is built the same way here.
    private static string ExpectedMonthLabel(int year, int month)
    {
        return $"{new DateTime(year, month, 1).ToString("MMMM")} {year}";
    }

    private static string ExpectedStartDate(
        int year,
        int month,
        int day = 1)
    {
        return $"{year:0000}-{month:00}-{day:00}";
    }

    // =========================================================
    // Filter builders (the sub-selector shape is pinned by
    // ValidatePeriodFilter: Monthly requires Month, Quarterly
    // requires Quarter with Month empty, Yearly forbids both)
    // =========================================================

    private static PeriodComparisonFilterDto MonthlyFilter(
        int? year = null,
        int? month = null)
    {
        var (defaultYear, defaultMonth) =
            LastMonthScope();

        return new PeriodComparisonFilterDto
        {
            Year = year ?? defaultYear,
            Period = EvaluationReportPeriod.Monthly,
            Month = month ?? defaultMonth,
            Quarter = null,
            HalfYear = null,
        };
    }

    private static PeriodComparisonFilterDto QuarterlyFilter(
        int year,
        int quarter)
    {
        return new PeriodComparisonFilterDto
        {
            Year = year,
            Period = EvaluationReportPeriod.Quarterly,
            Month = null,
            Quarter = quarter,
            HalfYear = null,
        };
    }


    // =========================================================
    // 1. Null filter guard (pinned message, same family as
    //    Coverage / Trend)
    // =========================================================

    [Fact]
    public async Task Pc_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetPeriodComparisonAsync(null!);

        Assert.False(result.Success);
        Assert.Equal(NullFilterMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2. Closed-scope guard for the CURRENT bucket (pinned
    //    messages fire before any row query)
    // =========================================================

    [Fact]
    public async Task Pc_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Pc_NonClosedCurrentPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        var (year, month) = LastMonthScope();

        AddPeriod(year, month, status);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Pc_FutureClosedPeriod_FailsWithPinnedMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(year, month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter(year, month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Pc_MonthOutOfRange_FailsValidationMessage()
    {
        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter(month: 13));

        Assert.False(result.Success);
        Assert.Equal(
            "Month must be between 1 and 12.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 3. Previous-period derivation (PC-Q3 + decision B):
    //    an OPEN immediately preceding period must never
    //    guard-fail - the walk continues to the latest earlier
    //    closed period of the same type
    // =========================================================

    [Fact]
    public async Task Pc_OpenImmediatePrevious_FallsBackToLatestEarlierClosed()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);
        var (earlierYear, earlierMonth) = MonthBefore(priorYear, priorMonth);

        AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        // The immediately preceding period exists but is NOT
        // closed - it must be skipped, never reported as a guard
        // failure for the previous side.
        AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Open);

        var earlier =
            AddPeriod(earlierYear, earlierMonth, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            earlier,
            AddEmployee("Earlier Worker"),
            EmployeeEvaluationStatus.Approved,
            70m);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            ExpectedMonthLabel(earlierYear, earlierMonth),
            data.PreviousPeriod!.Label);
        Assert.Equal(
            ExpectedStartDate(earlierYear, earlierMonth),
            data.PreviousPeriod!.StartDate);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.PreviousPeriod);
        Assert.Equal(70m, entry.PreviousPeriod!.Average);
    }

    [Fact]
    public async Task Pc_OnlyOpenPrevious_SucceedsWithNullPrevious()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);
        AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Open);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        // The previous side can never produce a guard failure -
        // no eligible earlier closed period is a PC-Q2 success.
        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Null(result.Data!.PreviousPeriod);
        Assert.Empty(result.Data!.Templates);
    }

    [Fact]
    public async Task Pc_YearBoundary_JanuaryCrossesToDecemberPreviousYear()
    {
        var currentYear = DateTime.Today.Year;
        var previousYear = currentYear - 1;

        var january =
            AddPeriod(currentYear, 1, EvaluationPeriodStatus.Closed);

        var december =
            AddPeriod(previousYear, 12, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Year Boundary");

        AddEvaluation(
            january,
            AddEmployee("January Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            template.Id);

        AddEvaluation(
            december,
            AddEmployee("December Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter(currentYear, 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(
            ExpectedMonthLabel(currentYear, 1),
            data.CurrentPeriod.Label);
        Assert.Equal(
            ExpectedStartDate(currentYear, 1),
            data.CurrentPeriod.StartDate);

        // The backward search crosses the calendar-year boundary
        // (never restricted to the same year - decision B).
        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            ExpectedMonthLabel(previousYear, 12),
            data.PreviousPeriod!.Label);
        Assert.Equal(
            ExpectedStartDate(previousYear, 12),
            data.PreviousPeriod!.StartDate);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.Comparison);
        Assert.Equal(10m, entry.Comparison!.DeltaPoints);
    }


    // =========================================================
    // 4. Approved-only (D1/Q3) + population (D7/Q4)
    // =========================================================

    [Fact]
    public async Task Pc_OnlyApprovedEvaluations_CountAndAverage()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Approved Only");

        AddEvaluation(
            current,
            AddEmployee("Submitted Current"),
            EmployeeEvaluationStatus.Submitted,
            40m,
            template.Id);

        AddEvaluation(
            current,
            AddEmployee("Approved Current"),
            EmployeeEvaluationStatus.Approved,
            80m,
            template.Id);

        // The previous period carries ONLY a Submitted row: its
        // approved side is empty -> nested previousPeriod null.
        AddEvaluation(
            previous,
            AddEmployee("Submitted Previous"),
            EmployeeEvaluationStatus.Submitted,
            10m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.PreviousPeriod);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.CurrentPeriod);

        // Only the Approved row surfaces - 80, never a blend of
        // the 40/80 pair and never a count of 2.
        Assert.Equal(80m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);

        Assert.Null(entry.PreviousPeriod);
        Assert.Null(entry.Comparison);
    }

    [Fact]
    public async Task Pc_InactiveEmployee_IsExcluded()
    {
        var (currentYear, currentMonth) = LastMonthScope();

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Population");

        AddEvaluation(
            current,
            AddEmployee("Active Worker"),
            EmployeeEvaluationStatus.Approved,
            80m,
            template.Id);

        AddEvaluation(
            current,
            AddEmployee("Inactive Worker", isActive: false),
            EmployeeEvaluationStatus.Approved,
            95m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        Assert.Equal(80m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);
    }


    // =========================================================
    // 5. No eligible previous period -> PC-Q2 SUCCESS with
    //    previousPeriod null and NO deltas anywhere
    // =========================================================

    [Fact]
    public async Task Pc_NoEligiblePrevious_SucceedsWithNullPreviousAndNoDeltas()
    {
        var (currentYear, currentMonth) = LastMonthScope();

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Current Only");

        AddEvaluation(
            current,
            AddEmployee("Current Worker"),
            EmployeeEvaluationStatus.Approved,
            84m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.CurrentPeriod);
        Assert.Null(data.PreviousPeriod);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.CurrentPeriod);
        Assert.Equal(84m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);

        Assert.Null(entry.PreviousPeriod);
        Assert.Null(entry.Comparison);
    }


    // =========================================================
    // 6. Nested structure + field pins (R1/R2/R4) - behavioural
    //    half; the reflection half is at the bottom of the file
    // =========================================================

    [Fact]
    public async Task Pc_NestedStructure_MetadataOnlyOnTopLevelPeriods()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Shared Metadata");

        AddEvaluation(
            current,
            AddEmployee("Now Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            template.Id);

        AddEvaluation(
            previous,
            AddEmployee("Before Worker"),
            EmployeeEvaluationStatus.Approved,
            75m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        // Top-level metadata: label + start date only, start date
        // formatted YYYY-MM-DD.
        Assert.Equal(
            ExpectedMonthLabel(currentYear, currentMonth),
            data.CurrentPeriod.Label);
        Assert.Matches(
            @"^\d{4}-\d{2}-\d{2}$",
            data.CurrentPeriod.StartDate);
        Assert.Equal(
            ExpectedStartDate(currentYear, currentMonth),
            data.CurrentPeriod.StartDate);

        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            ExpectedMonthLabel(priorYear, priorMonth),
            data.PreviousPeriod!.Label);
        Assert.Matches(
            @"^\d{4}-\d{2}-\d{2}$",
            data.PreviousPeriod!.StartDate);
        Assert.Equal(
            ExpectedStartDate(priorYear, priorMonth),
            data.PreviousPeriod!.StartDate);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.CurrentPeriod);
        Assert.Equal(85m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);

        Assert.NotNull(entry.PreviousPeriod);
        Assert.Equal(75m, entry.PreviousPeriod!.Average);
        Assert.Equal(1, entry.PreviousPeriod!.Count);

        Assert.NotNull(entry.Comparison);
        Assert.Equal(10m, entry.Comparison!.DeltaPoints);

        // 100 * 10 / 75 = 13.333... -> 13.33 (rounded 2 dp).
        Assert.Equal(13.33m, entry.Comparison!.DeltaPercent);

        // R2: the template-level side types never expose the
        // metadata field names (reflection pins below assert the
        // exact property sets).
        Assert.Null(
            typeof(PeriodComparisonTemplatePeriodDto)
                .GetProperty("Label"));
        Assert.Null(
            typeof(PeriodComparisonTemplatePeriodDto)
                .GetProperty("StartDate"));
    }


    // =========================================================
    // 7. Delta sign = Current - Previous (T3)
    // =========================================================

    [Fact]
    public async Task Pc_DeltaSign_PositiveWhenCurrentHigher()
    {
        var template = await SeedSharedDeltaPeriodsAsync(
            currentScore: 90m,
            previousScore: 80m);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry =
            Assert.Single(
                result.Data!.Templates,
                e => e.TemplateId == template.Id);

        Assert.NotNull(entry.Comparison);
        Assert.Equal(10m, entry.Comparison!.DeltaPoints);
        Assert.Equal(12.5m, entry.Comparison!.DeltaPercent);
    }

    [Fact]
    public async Task Pc_DeltaSign_NegativeWhenCurrentLower()
    {
        var template = await SeedSharedDeltaPeriodsAsync(
            currentScore: 70m,
            previousScore: 90m);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry =
            Assert.Single(
                result.Data!.Templates,
                e => e.TemplateId == template.Id);

        Assert.NotNull(entry.Comparison);

        // Current - Previous: 70 - 90 = -20 (negative = current
        // lower); DeltaPercent keeps the same sign:
        // 100 * -20 / 90 = -22.222... -> -22.22.
        Assert.Equal(-20m, entry.Comparison!.DeltaPoints);
        Assert.Equal(-22.22m, entry.Comparison!.DeltaPercent);
    }

    private async Task<EvaluationTemplate> SeedSharedDeltaPeriodsAsync(
        decimal currentScore,
        decimal previousScore)
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Delta");

        AddEvaluation(
            current,
            AddEmployee("Delta Current"),
            EmployeeEvaluationStatus.Approved,
            currentScore,
            template.Id);

        AddEvaluation(
            previous,
            AddEmployee("Delta Previous"),
            EmployeeEvaluationStatus.Approved,
            previousScore,
            template.Id);

        return await Task.FromResult(template);
    }


    // =========================================================
    // 8. Window eligibility (section 4.3): incomplete and
    //    overlapping previous periods are excluded
    // =========================================================

    [Fact]
    public async Task Pc_IncompleteQuarter_MissingMonth_IsExcluded()
    {
        var year = DateTime.Today.Year - 1;

        // Current bucket: Q1 - all three months closed.
        AddPeriod(year, 1, EvaluationPeriodStatus.Closed);
        AddPeriod(year, 2, EvaluationPeriodStatus.Closed);
        AddPeriod(year, 3, EvaluationPeriodStatus.Closed);

        // Immediately preceding Q4 of the previous year is
        // INCOMPLETE (November is missing) -> excluded, even
        // though both existing rows are Closed.
        AddPeriod(year - 1, 10, EvaluationPeriodStatus.Closed);
        AddPeriod(year - 1, 12, EvaluationPeriodStatus.Closed);

        // Latest COMPLETE earlier closed quarter -> selected.
        AddPeriod(year - 1, 7, EvaluationPeriodStatus.Closed);
        AddPeriod(year - 1, 8, EvaluationPeriodStatus.Closed);
        AddPeriod(year - 1, 9, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetPeriodComparisonAsync(
                QuarterlyFilter(year, 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            $"Q3 {year - 1}",
            data.PreviousPeriod!.Label);
        Assert.Equal(
            ExpectedStartDate(year - 1, 7),
            data.PreviousPeriod!.StartDate);

        Assert.DoesNotContain(
            data.Templates,
            e => e.Comparison != null);
    }

    [Fact]
    public async Task Pc_IncompleteMonth_TruncatedRow_IsExcluded()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);
        var (earlierYear, earlierMonth) = MonthBefore(priorYear, priorMonth);

        AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        // The immediately preceding period row is Closed but
        // truncated (ends on the 15th) -> the period is
        // incomplete -> excluded.
        AddPeriod(
            priorYear,
            priorMonth,
            EvaluationPeriodStatus.Closed,
            new DateOnly(priorYear, priorMonth, 15));

        AddPeriod(earlierYear, earlierMonth, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            ExpectedMonthLabel(earlierYear, earlierMonth),
            data.PreviousPeriod!.Label);
        Assert.Equal(
            ExpectedStartDate(earlierYear, earlierMonth),
            data.PreviousPeriod!.StartDate);
    }

    [Fact]
    public async Task Pc_OverlappingPrevious_IsExcludedDefensively()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);
        var (earlierYear, earlierMonth) = MonthBefore(priorYear, priorMonth);

        AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        // The immediately preceding period row is Closed and
        // covers its own month, but its EndDate reaches INTO the
        // current window -> overlapping -> excluded (defensive
        // rule; the existing system rules permit no such rows).
        AddPeriod(
            priorYear,
            priorMonth,
            EvaluationPeriodStatus.Closed,
            new DateOnly(currentYear, currentMonth, 15));

        AddPeriod(earlierYear, earlierMonth, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.PreviousPeriod);
        Assert.Equal(
            ExpectedMonthLabel(earlierYear, earlierMonth),
            data.PreviousPeriod!.Label);
        Assert.Equal(
            ExpectedStartDate(earlierYear, earlierMonth),
            data.PreviousPeriod!.StartDate);
    }


    // =========================================================
    // 9. Rounding (2026-11-21): employee .005 banker's rounding
    //    FIRST, template = equal-weight of the already-rounded
    //    employee means rounded 2 dp again, deltas from the
    //    displayed values
    // =========================================================

    [Fact]
    public async Task Pc_Rounding_EmployeeBankerThenEqualWeightThenDeltaFromDisplayed()
    {
        var year = DateTime.Today.Year - 1;

        // Current bucket: Q1 (all three months closed).
        var january =
            AddPeriod(year, 1, EvaluationPeriodStatus.Closed);

        var february =
            AddPeriod(year, 2, EvaluationPeriodStatus.Closed);

        AddPeriod(year, 3, EvaluationPeriodStatus.Closed);

        // Previous bucket: Q4 of the year before (complete +
        // closed).
        var october =
            AddPeriod(year - 1, 10, EvaluationPeriodStatus.Closed);

        AddPeriod(year - 1, 11, EvaluationPeriodStatus.Closed);
        AddPeriod(year - 1, 12, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Rounding");

        var alice =
            AddEmployee("Alice");

        var bob =
            AddEmployee("Bob");

        // Alice's within-quarter mean = (80.00 + 80.01) / 2 =
        // 80.005 -> Math.Round(80.005, 2) banker's (ToEven) =
        // 80.00 (away-from-zero would give 80.01).
        AddEvaluation(
            january,
            alice,
            EmployeeEvaluationStatus.Approved,
            80.00m,
            template.Id);

        AddEvaluation(
            february,
            alice,
            EmployeeEvaluationStatus.Approved,
            80.01m,
            template.Id);

        AddEvaluation(
            january,
            bob,
            EmployeeEvaluationStatus.Approved,
            60.01m,
            template.Id);

        var carol =
            AddEmployee("Carol");

        AddEvaluation(
            october,
            carol,
            EmployeeEvaluationStatus.Approved,
            65.00m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                QuarterlyFilter(year, 1));

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        Assert.NotNull(entry.CurrentPeriod);

        // Equal-weight of the ROUNDED employee means:
        // (80.00 + 60.01) / 2 = 70.005 -> ToEven -> 70.00.
        // Away-from-zero employee rounding would give 70.01 and
        // skipping the employee rounding would give 70.01 as
        // well - both are rejected by this pin. The raw row mean
        // (73.34) must never appear.
        Assert.Equal(70.00m, entry.CurrentPeriod!.Average);
        Assert.NotEqual(70.01m, entry.CurrentPeriod!.Average);
        Assert.NotEqual(73.34m, entry.CurrentPeriod!.Average);
        Assert.Equal(3, entry.CurrentPeriod!.Count);

        Assert.NotNull(entry.PreviousPeriod);
        Assert.Equal(65.00m, entry.PreviousPeriod!.Average);
        Assert.Equal(1, entry.PreviousPeriod!.Count);

        Assert.NotNull(entry.Comparison);

        // Delta from the DISPLAYED rounded averages:
        // 70.00 - 65.00 = 5.00 (an unrounded 70.0075 would give
        // 5.01); DeltaPercent = 100 * 5 / 65 = 7.6923... -> 7.69.
        Assert.Equal(5.00m, entry.Comparison!.DeltaPoints);
        Assert.NotEqual(5.01m, entry.Comparison!.DeltaPoints);
        Assert.Equal(7.69m, entry.Comparison!.DeltaPercent);
    }


    // =========================================================
    // 10. Empty side -> null (never a fabricated 0) while a
    //     truthful computed 0 stays 0 (Q6.5)
    // =========================================================

    [Fact]
    public async Task Pc_EmptyPreviousSide_NestedPreviousNull_NotZero()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Empty Side");

        AddEvaluation(
            current,
            AddEmployee("Only Current"),
            EmployeeEvaluationStatus.Approved,
            77m,
            template.Id);

        // The previous PERIOD exists (closed, eligible) but
        // carries no approved evaluations at all.
        Assert.NotNull(previous);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.CurrentPeriod);
        Assert.NotNull(data.PreviousPeriod);

        var entry = Assert.Single(data.Templates);

        Assert.NotNull(entry.CurrentPeriod);
        Assert.Equal(77m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);

        // Empty side -> the whole nested object is null (never
        // Average = 0 / Count = 0).
        Assert.Null(entry.PreviousPeriod);
        Assert.Null(entry.Comparison);
    }

    [Fact]
    public async Task Pc_TruthfulZeroAverage_StaysZero()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Zero");

        AddEvaluation(
            current,
            AddEmployee("Zero Current"),
            EmployeeEvaluationStatus.Approved,
            0m,
            template.Id);

        AddEvaluation(
            previous,
            AddEmployee("Fifty Previous"),
            EmployeeEvaluationStatus.Approved,
            50m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        Assert.NotNull(entry.CurrentPeriod);

        // A truthful computed 0 stays 0 - never converted to null.
        Assert.Equal(0m, entry.CurrentPeriod!.Average);
        Assert.Equal(1, entry.CurrentPeriod!.Count);

        Assert.NotNull(entry.Comparison);
        Assert.Equal(-50m, entry.Comparison!.DeltaPoints);
        Assert.Equal(-100m, entry.Comparison!.DeltaPercent);
    }


    // =========================================================
    // 11. DeltaPercent null guards (never divide by zero, never
    //     NaN/Infinity)
    // =========================================================

    [Fact]
    public async Task Pc_DeltaPercent_NullWhenPreviousAverageZero()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Zero Previous");

        AddEvaluation(
            current,
            AddEmployee("Fifty Current"),
            EmployeeEvaluationStatus.Approved,
            50m,
            template.Id);

        AddEvaluation(
            previous,
            AddEmployee("Zero Previous Worker"),
            EmployeeEvaluationStatus.Approved,
            0m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        Assert.NotNull(entry.Comparison);

        // The previous average is 0: DeltaPoints is still
        // computed (50 - 0) while DeltaPercent is null - never a
        // division by zero, never NaN/Infinity/sentinel.
        Assert.Equal(50m, entry.Comparison!.DeltaPoints);
        Assert.Null(entry.Comparison!.DeltaPercent);
    }


    // =========================================================
    // 12. Per-template grouping, union, ordering (PC-Q1 / PC-Q4 /
    //     R3 / E) - never a cross-template aggregate
    // =========================================================

    [Fact]
    public async Task Pc_UnionOfTemplates_OneEntryPerIdAsc_NoCrossTemplateAggregate()
    {
        var (currentYear, currentMonth) = LastMonthScope();
        var (priorYear, priorMonth) = MonthBefore(currentYear, currentMonth);

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var previous =
            AddPeriod(priorYear, priorMonth, EvaluationPeriodStatus.Closed);

        var shared = AddTemplate("Shared");
        var currentOnly = AddTemplate("Current Only");
        var previousOnly = AddTemplate("Previous Only");

        AddEvaluation(
            current,
            AddEmployee("Shared Now"),
            EmployeeEvaluationStatus.Approved,
            90m,
            shared.Id);

        AddEvaluation(
            current,
            AddEmployee("Current Only Worker"),
            EmployeeEvaluationStatus.Approved,
            60m,
            currentOnly.Id);

        AddEvaluation(
            previous,
            AddEmployee("Shared Before"),
            EmployeeEvaluationStatus.Approved,
            70m,
            shared.Id);

        AddEvaluation(
            previous,
            AddEmployee("Previous Only Worker"),
            EmployeeEvaluationStatus.Approved,
            50m,
            previousOnly.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entries = result.Data!.Templates;

        // Union: exactly one entry per TemplateId (R3).
        Assert.Equal(3, entries.Count);

        Assert.Equal(
            new[] { shared.Id, currentOnly.Id, previousOnly.Id }
                .OrderBy(id => id),
            entries.Select(e => e.TemplateId));

        var byId =
            entries.ToDictionary(e => e.TemplateId);

        // Shared template: both sides + comparison.
        var sharedEntry = byId[shared.Id];

        Assert.Equal(90m, sharedEntry.CurrentPeriod!.Average);
        Assert.Equal(70m, sharedEntry.PreviousPeriod!.Average);
        Assert.Equal(20m, sharedEntry.Comparison!.DeltaPoints);

        // 100 * 20 / 70 = 28.5714... -> 28.57.
        Assert.Equal(28.57m, sharedEntry.Comparison!.DeltaPercent);

        // Current-only template: previous side null, no
        // comparison and no assessment (PC-Q4).
        var currentEntry = byId[currentOnly.Id];

        Assert.Equal(60m, currentEntry.CurrentPeriod!.Average);
        Assert.Equal(1, currentEntry.CurrentPeriod!.Count);
        Assert.Null(currentEntry.PreviousPeriod);
        Assert.Null(currentEntry.Comparison);

        // Previous-only template: current side null, no
        // comparison and no assessment (PC-Q4).
        var previousEntry = byId[previousOnly.Id];

        Assert.Null(previousEntry.CurrentPeriod);
        Assert.Equal(50m, previousEntry.PreviousPeriod!.Average);
        Assert.Equal(1, previousEntry.PreviousPeriod!.Count);
        Assert.Null(previousEntry.Comparison);

        // No cross-template aggregate ever: the blended current
        // average of (90 + 60) / 2 = 75 (or a count of 2) must
        // never appear on any entry.
        Assert.DoesNotContain(
            entries,
            e => e.CurrentPeriod?.Average == 75m);

        Assert.DoesNotContain(
            entries,
            e => e.CurrentPeriod?.Count == 2 &&
                 e.TemplateId != shared.Id);
    }


    // =========================================================
    // 13. Template metadata (E4/PV9)
    // =========================================================

    [Fact]
    public async Task Pc_SoftDeletedTemplate_KeepsOriginalNameAndFlag()
    {
        var (currentYear, currentMonth) = LastMonthScope();

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        var template =
            AddTemplate("Legacy Metrics", isDeleted: true);

        AddEvaluation(
            current,
            AddEmployee("Legacy Worker"),
            EmployeeEvaluationStatus.Approved,
            90m,
            template.Id);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        // Original name + flag (Overview Summary behaviour); the
        // scores stay grouped on the stored TemplateId column.
        Assert.Equal(template.Name, entry.TemplateName);
        Assert.True(entry.TemplateIsDeleted);
        Assert.Equal(90m, entry.CurrentPeriod!.Average);
        Assert.DoesNotContain(
            "(Deleted)",
            entry.TemplateName!);
    }

    [Fact]
    public async Task Pc_UnresolvableTemplate_NameIsNullAndFlagFalse()
    {
        var (currentYear, currentMonth) = LastMonthScope();

        var current =
            AddPeriod(currentYear, currentMonth, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            current,
            AddEmployee("Orphan Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            templateId: 999999);

        var result =
            await _queries.GetPeriodComparisonAsync(
                MonthlyFilter());

        Assert.True(result.Success, result.Message);

        var entry = Assert.Single(result.Data!.Templates);

        Assert.Equal(999999, entry.TemplateId);
        Assert.Null(entry.TemplateName);
        Assert.False(entry.TemplateIsDeleted);
        Assert.Equal(85m, entry.CurrentPeriod!.Average);
    }


    // =========================================================
    // 14. Filter contract (D5 / section 4.4) - reflection
    // =========================================================

    [Fact]
    public void Pc_FilterDto_ExposesExactlyThePinnedShape()
    {
        var names =
            typeof(PeriodComparisonFilterDto)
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
                n.Contains("Template", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Department", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Size", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Index", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(PeriodComparisonFilterDto)
                .GetProperty(nameof(PeriodComparisonFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(PeriodComparisonFilterDto)
                .GetProperty(nameof(PeriodComparisonFilterDto.Period))!
                .PropertyType);

        Assert.All(
            new[]
            {
                nameof(PeriodComparisonFilterDto.Month),
                nameof(PeriodComparisonFilterDto.Quarter),
                nameof(PeriodComparisonFilterDto.HalfYear),
            },
            name =>
                Assert.Equal(
                    typeof(int?),
                    typeof(PeriodComparisonFilterDto)
                        .GetProperty(name)!
                        .PropertyType));

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new PeriodComparisonFilterDto().Period);
    }


    // =========================================================
    // 15. Response DTO contract - reflection (R1/R2/R4)
    // =========================================================

    private static IReadOnlyList<Type> CollectPeriodComparisonDtoGraph()
    {
        var seen =
            new HashSet<Type>();

        var queue =
            new Queue<Type>();

        queue.Enqueue(typeof(PeriodComparisonDto));

        while (queue.Count > 0)
        {
            var type =
                queue.Dequeue();

            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var property in type.GetProperties())
            {
                var propertyType =
                    Nullable.GetUnderlyingType(property.PropertyType)
                    ?? property.PropertyType;

                if (propertyType == typeof(string) ||
                    propertyType.IsPrimitive ||
                    propertyType.IsEnum ||
                    propertyType == typeof(decimal))
                {
                    continue;
                }

                if (propertyType.IsGenericType &&
                    propertyType.GetGenericTypeDefinition() ==
                        typeof(List<>))
                {
                    queue.Enqueue(
                        propertyType.GetGenericArguments()[0]);

                    continue;
                }

                if (propertyType.Namespace ==
                    typeof(PeriodComparisonDto).Namespace)
                {
                    queue.Enqueue(propertyType);
                }
            }
        }

        return seen.ToList();
    }

    [Fact]
    public void Pc_PeriodComparisonDto_Graph_HasNoPreviousCountProperty()
    {
        var graph =
            CollectPeriodComparisonDtoGraph();

        // Sanity: the walk really visits every PC response type.
        Assert.Contains(typeof(PeriodComparisonDto), graph);
        Assert.Contains(typeof(PeriodComparisonPeriodDto), graph);
        Assert.Contains(typeof(PeriodComparisonTemplateDto), graph);
        Assert.Contains(typeof(PeriodComparisonTemplatePeriodDto), graph);
        Assert.Contains(typeof(PeriodComparisonDeltaDto), graph);

        // R1: no previousCount anywhere in the DTO graph - the
        // approved PreviousCount fallback is presentation-only.
        Assert.All(
            graph,
            type =>
                Assert.DoesNotContain(
                    type.GetProperties(),
                    p => string.Equals(
                        p.Name,
                        "PreviousCount",
                        StringComparison.OrdinalIgnoreCase)));

        Assert.Null(
            typeof(PeriodComparisonDto)
                .GetProperty("PreviousCount"));
    }

    [Fact]
    public void Pc_PeriodMetadataDto_ExposesOnlyLabelAndStartDate()
    {
        var names =
            typeof(PeriodComparisonPeriodDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        Assert.Equal(
            new[] { "Label", "StartDate" }
                .OrderBy(x => x, StringComparer.Ordinal),
            names.OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(string),
            typeof(PeriodComparisonPeriodDto)
                .GetProperty("Label")!
                .PropertyType);

        Assert.Equal(
            typeof(string),
            typeof(PeriodComparisonPeriodDto)
                .GetProperty("StartDate")!
                .PropertyType);
    }

    [Fact]
    public void Pc_TemplateSideDto_ExposesOnlyAverageAndCount()
    {
        var names =
            typeof(PeriodComparisonTemplatePeriodDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        Assert.Equal(
            new[] { "Average", "Count" }
                .OrderBy(x => x, StringComparer.Ordinal),
            names.OrderBy(x => x, StringComparer.Ordinal));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("Label", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("StartDate", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(decimal?),
            typeof(PeriodComparisonTemplatePeriodDto)
                .GetProperty("Average")!
                .PropertyType);

        Assert.Equal(
            typeof(int),
            typeof(PeriodComparisonTemplatePeriodDto)
                .GetProperty("Count")!
                .PropertyType);
    }

    [Fact]
    public void Pc_TemplateEntryAndDeltaDto_ExposePinnedFields()
    {
        var entryNames =
            typeof(PeriodComparisonTemplateDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        var expectedEntry =
            new[]
            {
                nameof(PeriodComparisonTemplateDto.TemplateId),
                nameof(PeriodComparisonTemplateDto.TemplateName),
                nameof(PeriodComparisonTemplateDto.TemplateIsDeleted),
                nameof(PeriodComparisonTemplateDto.CurrentPeriod),
                nameof(PeriodComparisonTemplateDto.PreviousPeriod),
                nameof(PeriodComparisonTemplateDto.Comparison),
            };

        Assert.Equal(
            expectedEntry.OrderBy(x => x, StringComparer.Ordinal),
            entryNames.OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(int),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("TemplateId")!
                .PropertyType);

        Assert.Equal(
            typeof(string),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("TemplateName")!
                .PropertyType);

        Assert.Equal(
            typeof(bool),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("TemplateIsDeleted")!
                .PropertyType);

        Assert.Equal(
            typeof(PeriodComparisonTemplatePeriodDto),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("CurrentPeriod")!
                .PropertyType);

        Assert.Equal(
            typeof(PeriodComparisonTemplatePeriodDto),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("PreviousPeriod")!
                .PropertyType);

        Assert.Equal(
            typeof(PeriodComparisonDeltaDto),
            typeof(PeriodComparisonTemplateDto)
                .GetProperty("Comparison")!
                .PropertyType);

        var deltaNames =
            typeof(PeriodComparisonDeltaDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        Assert.Equal(
            new[] { "DeltaPercent", "DeltaPoints" },
            deltaNames.OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(decimal?),
            typeof(PeriodComparisonDeltaDto)
                .GetProperty("DeltaPoints")!
                .PropertyType);

        Assert.Equal(
            typeof(decimal?),
            typeof(PeriodComparisonDeltaDto)
                .GetProperty("DeltaPercent")!
                .PropertyType);
    }

    [Fact]
    public void Pc_TopLevelMetadataDto_ExposesThePinnedFields()
    {
        var names =
            typeof(PeriodComparisonDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        var expected =
            new[]
            {
                nameof(PeriodComparisonDto.CurrentPeriod),
                nameof(PeriodComparisonDto.PreviousPeriod),
                nameof(PeriodComparisonDto.Templates),
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            names.OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(PeriodComparisonPeriodDto),
            typeof(PeriodComparisonDto)
                .GetProperty("CurrentPeriod")!
                .PropertyType);

        Assert.Equal(
            typeof(PeriodComparisonPeriodDto),
            typeof(PeriodComparisonDto)
                .GetProperty("PreviousPeriod")!
                .PropertyType);

        Assert.Equal(
            typeof(List<PeriodComparisonTemplateDto>),
            typeof(PeriodComparisonDto)
                .GetProperty("Templates")!
                .PropertyType);
    }
}
