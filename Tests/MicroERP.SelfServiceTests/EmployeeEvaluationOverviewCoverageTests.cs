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
// Evaluation Coverage (Overview Group 6) - Q6.3 + PV6 contract:
//   1. closed-scope guard failure messages are pinned and fire
//      before any aggregation (D2);
//   2. denominator 0 -> CompletionRate null, never 0 (Q6.5);
//      numerator 0 over a non-empty denominator -> truthful 0;
//   3. population is IsActive == true + global IsDeleted == false
//      with NO EmployeeStatus condition (D7/Q4) - inactive and
//      soft-deleted employees leave BOTH the denominator and the
//      numerator; OnLeave + IsActive == true stays included;
//   4. Approved-only numerator (D1/Q3) across all five statuses;
//   5. math: 3 eligible x 2 closed periods = 6 opportunities,
//      4 covered -> 66.67% (Math.Round 2dp), and the Q6.3
//      "unique != rate" example (2 unique / 20 opportunities =
//      10.00%);
//   6. D5 contract: the filter DTO exposes exactly
//      Year/Period/Month/Quarter/HalfYear (no From-To, no
//      Status/EmployeeStatus) and the response DTO exactly the six
//      provisional coverage fields;
//   7. PV6 hire boundary: hired strictly before the period start
//      is in that period's denominator, hired on/after is not;
//   8. EF -> SQL translation guard for the coverage query shape
//      (inline replication - the P1 helpers are private; precedent
//      AttendanceDeductionReportQueriesTests.cs:642-680).
// The authorization reflection pin for the future
// reports/overview/coverage action is DEFERRED to the main-session
// integration step: EmployeeEvaluationOverviewController still
// declares zero actions while this file is written.
// Harness: EF InMemory, Guid-unique store per test, the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs) reused -
// never redefined here.
// =========================================================
public sealed class EmployeeEvaluationOverviewCoverageTests : IDisposable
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

    // Default hire date for "was employed long before the scope"
    // employees; PV6 boundary tests override it per employee. It
    // must sit strictly before EVERY seeded period start (the
    // month-1 periods start on PastYear-01-01, so a PastYear hire
    // would be prorated out of them per PV6).
    private static readonly DateTime DefaultHireDate =
        new DateTime(PastYear - 1, 6, 1);

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    private readonly Department _department;

    private readonly string _evaluatorId;

    public EmployeeEvaluationOverviewCoverageTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-overview-coverage-{Guid.NewGuid()}")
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
            AddUser("Coverage Evaluator");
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
        DateTime? hireDate = null,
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
            HireDate = hireDate ?? DefaultHireDate,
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
        decimal totalScore = 85m)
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

    private static OverviewCoverageFilterDto CoverageFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null)
    {
        return new OverviewCoverageFilterDto
        {
            Year = year ?? PastYear,
            Period = period,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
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
    // 1. Closed-scope guard failure paths (exact pinned messages)
    // =========================================================

    [Fact]
    public async Task Coverage_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Coverage_NonClosedPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Coverage_FutureClosedPeriod_FailsWithPinnedMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(year, month: month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 1b. Filter validation failures (ValidatePeriodFilter via
    //     ResolveOverviewScopeAsync - before the guard)
    // =========================================================

    [Fact]
    public async Task Coverage_InvalidYear_FailsValidation()
    {
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(year: 0));

        Assert.False(result.Success);
        Assert.Equal(
            "Year must be greater than zero.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Coverage_UndefinedPeriod_FailsValidation()
    {
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(
                    period: (EvaluationReportPeriod)99));

        Assert.False(result.Success);
        Assert.Equal(
            "Invalid evaluation report period.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Coverage_MonthlyWithoutMonth_FailsValidation()
    {
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(month: null));

        Assert.False(result.Success);
        Assert.Equal(
            "Month is required for monthly reports.",
            result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Coverage_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetOverviewCoverageAsync(null!);

        Assert.False(result.Success);
        Assert.Equal(
            "Report filter is required.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2. Denominator 0 -> CompletionRate null, never 0 (Q6.5)
    // =========================================================

    [Fact]
    public async Task Coverage_ZeroEligibleEmployees_ReturnsNullCompletionRate()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee(
            "Inactive One", isActive: false);
        AddEmployee(
            "Inactive Two", isActive: false);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(0, data.EligibleEmployees);
        Assert.Equal(1, data.ClosedPeriodsInScope);
        Assert.Equal(0, data.Opportunities);
        Assert.Equal(0, data.CoveredOpportunities);
        Assert.Null(data.CompletionRate);
        Assert.NotEqual(0m, data.CompletionRate);
        Assert.Equal(0, data.UniqueEmployeesEvaluated);
    }

    [Fact]
    public async Task Coverage_AllEmployeesHiredOnOrAfterPeriodStart_ReturnsNullCompletionRate()
    {
        // PV6: hired ON the start date (and after it) never enters
        // that period's denominator -> opportunities stay 0 even
        // though two employees are eligible.
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee(
            "Hired On Start",
            new DateTime(PastYear, 3, 1));

        AddEmployee(
            "Hired After Start",
            new DateTime(PastYear, 3, 15));

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(2, data.EligibleEmployees);
        Assert.Equal(0, data.Opportunities);
        Assert.Null(data.CompletionRate);
        Assert.NotEqual(0m, data.CompletionRate);
    }


    // =========================================================
    // 3 + 12. Numerator 0 over a non-empty denominator -> 0,
    //          which is also the Q6.5 empty-success contract
    //          (valid closed scope, zero evaluations: success with
    //          truthful backend zeros; null only for a zero
    //          denominator, asserted in the tests above)
    // =========================================================

    [Fact]
    public async Task Coverage_ValidScopeWithZeroEvaluations_ReturnsSuccessWithTruthfulZeros()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee("Active Worker");

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var data = result.Data!;

        Assert.Equal(1, data.EligibleEmployees);
        Assert.Equal(1, data.ClosedPeriodsInScope);
        Assert.Equal(1, data.Opportunities);
        Assert.Equal(0, data.CoveredOpportunities);
        Assert.Equal(0m, data.CompletionRate);
        Assert.Equal(0, data.UniqueEmployeesEvaluated);
    }


    // =========================================================
    // 4. Population eligibility (D7/Q4 + PV6 intersection)
    // =========================================================

    [Fact]
    public async Task Coverage_InactiveEmployee_ExcludedFromDenominatorAndNumerator()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var active =
            AddEmployee("Active Worker");

        var inactive =
            AddEmployee("Inactive Worker", isActive: false);

        AddEvaluation(period, active, EmployeeEvaluationStatus.Approved);
        AddEvaluation(period, inactive, EmployeeEvaluationStatus.Approved);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        // The inactive employee leaves E, so their Approved
        // evaluation can neither raise the numerator nor the
        // unique count (C6: asymmetric counting is rejected).
        Assert.Equal(1, data.EligibleEmployees);
        Assert.Equal(1, data.Opportunities);
        Assert.Equal(1, data.CoveredOpportunities);
        Assert.Equal(1, data.UniqueEmployeesEvaluated);
        Assert.Equal(100m, data.CompletionRate);
    }

    [Fact]
    public async Task Coverage_OnLeaveWithIsActiveTrue_IsIncluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var onLeave =
            AddEmployee(
                "On Leave Worker",
                status: EmployeeStatus.OnLeave);

        AddEvaluation(period, onLeave, EmployeeEvaluationStatus.Approved);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(1, data.EligibleEmployees);
        Assert.Equal(1, data.Opportunities);
        Assert.Equal(1, data.CoveredOpportunities);
        Assert.Equal(1, data.UniqueEmployeesEvaluated);
        Assert.Equal(100m, data.CompletionRate);
    }

    [Fact]
    public async Task Coverage_SoftDeletedEmployee_ExcludedFromDenominatorAndNumerator()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var deleted =
            AddEmployee("Deleted Worker", isDeleted: true);

        AddEvaluation(period, deleted, EmployeeEvaluationStatus.Approved);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(0, data.EligibleEmployees);
        Assert.Equal(0, data.Opportunities);
        Assert.Equal(0, data.CoveredOpportunities);
        Assert.Equal(0, data.UniqueEmployeesEvaluated);
        Assert.Null(data.CompletionRate);
    }

    [Fact]
    public async Task Coverage_SoftDeletedEvaluation_ExcludedFromNumerator()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var active =
            AddEmployee("Active Worker");

        var evaluation =
            AddEvaluation(
                period,
                active,
                EmployeeEvaluationStatus.Approved);

        evaluation.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        // Employee stays eligible; the soft-deleted evaluation is
        // hidden by the global filter, so the pair is uncovered.
        Assert.Equal(1, data.EligibleEmployees);
        Assert.Equal(1, data.Opportunities);
        Assert.Equal(0, data.CoveredOpportunities);
        Assert.Equal(0, data.UniqueEmployeesEvaluated);
        Assert.Equal(0m, data.CompletionRate);
    }


    // =========================================================
    // 5. Approved-only numerator (D1/Q3) - all five statuses
    // =========================================================

    [Fact]
    public async Task Coverage_OnlyApprovedEvaluationsRaiseTheNumerator()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft);

        AddEvaluation(
            period,
            AddEmployee("In Progress Worker"),
            EmployeeEvaluationStatus.InProgress);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker"),
            EmployeeEvaluationStatus.Submitted);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker"),
            EmployeeEvaluationStatus.Rejected);

        AddEvaluation(
            period,
            AddEmployee("Approved Worker"),
            EmployeeEvaluationStatus.Approved);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(5, data.EligibleEmployees);
        Assert.Equal(5, data.Opportunities);
        Assert.Equal(1, data.CoveredOpportunities);
        Assert.Equal(1, data.UniqueEmployeesEvaluated);
        Assert.Equal(20m, data.CompletionRate);
    }


    // =========================================================
    // 6. Math fixture: 3 eligible x 2 closed periods = 6
    //    opportunities, 4 covered -> 66.67% (2dp rounding)
    // =========================================================

    [Fact]
    public async Task Coverage_ThreeEmployeesTwoPeriodsFourCovered_Returns66_67Percent()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var alice = AddEmployee("Alice");
        var bob = AddEmployee("Bob");
        var carol = AddEmployee("Carol");

        // Alice covered in both periods, Bob and Carol in one each
        AddEvaluation(periodOne, alice, EmployeeEvaluationStatus.Approved);
        AddEvaluation(periodTwo, alice, EmployeeEvaluationStatus.Approved);
        AddEvaluation(periodOne, bob, EmployeeEvaluationStatus.Approved);
        AddEvaluation(periodTwo, carol, EmployeeEvaluationStatus.Approved);

        // Quarter 1 covers months 1-3; only months 1 and 2 exist
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(3, data.EligibleEmployees);
        Assert.Equal(2, data.ClosedPeriodsInScope);
        Assert.Equal(6, data.Opportunities);
        Assert.Equal(4, data.CoveredOpportunities);
        Assert.Equal(66.67m, data.CompletionRate);
        Assert.Equal(3, data.UniqueEmployeesEvaluated);
    }


    // =========================================================
    // 7. Unique != rate (Q6.3 separate indicator): 2 employees,
    //    10 closed periods, 2 covered -> unique 2 but 10.00%
    // =========================================================

    [Fact]
    public async Task Coverage_UniqueEmployeesEvaluated_IsNotTheCompletionRate()
    {
        var firstPeriod =
            AddPeriod(
                PastYear,
                1,
                EvaluationPeriodStatus.Closed);

        var secondPeriod =
            AddPeriod(
                PastYear,
                2,
                EvaluationPeriodStatus.Closed);

        for (var month = 3; month <= 10; month++)
        {
            AddPeriod(
                PastYear,
                month,
                EvaluationPeriodStatus.Closed);
        }

        var employeeOne = AddEmployee("Covered One");
        var employeeTwo = AddEmployee("Covered Two");

        AddEvaluation(
            firstPeriod,
            employeeOne,
            EmployeeEvaluationStatus.Approved);

        AddEvaluation(
            secondPeriod,
            employeeTwo,
            EmployeeEvaluationStatus.Approved);

        // Yearly scope without narrowing selectors: all 12 months
        // are in scope, 10 closed period rows exist -> |S| = 10.
        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter(
                    period: EvaluationReportPeriod.Yearly,
                    month: null));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(2, data.EligibleEmployees);
        Assert.Equal(10, data.ClosedPeriodsInScope);
        Assert.Equal(20, data.Opportunities);
        Assert.Equal(2, data.CoveredOpportunities);
        Assert.Equal(10.00m, data.CompletionRate);
        Assert.Equal(2, data.UniqueEmployeesEvaluated);

        // The two indicators answer different questions and must
        // not be folded into each other (Q6.3).
        Assert.NotEqual(
            (decimal)data.UniqueEmployeesEvaluated,
            data.CompletionRate);
    }


    // =========================================================
    // 8. D5 / contract reflection tests (exact DTO shapes)
    // =========================================================

    [Fact]
    public void CoverageFilterDto_ExposesExactlyTheD5ConformantShape()
    {
        var names =
            typeof(OverviewCoverageFilterDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        var expected =
            new[] { "Year", "Period", "Month", "Quarter", "HalfYear" };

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
                n.Contains("EmployeeStatus", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(OverviewCoverageFilterDto)
                .GetProperty(nameof(OverviewCoverageFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(OverviewCoverageFilterDto)
                .GetProperty(nameof(OverviewCoverageFilterDto.Period))!
                .PropertyType);

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new OverviewCoverageFilterDto().Period);
    }

    [Fact]
    public void CoverageDto_ExposesExactlyTheSixProvisionalFields()
    {
        var properties =
            typeof(OverviewCoverageDto)
                .GetProperties();

        var expected =
            new[]
            {
                nameof(OverviewCoverageDto.EligibleEmployees),
                nameof(OverviewCoverageDto.ClosedPeriodsInScope),
                nameof(OverviewCoverageDto.Opportunities),
                nameof(OverviewCoverageDto.CoveredOpportunities),
                nameof(OverviewCoverageDto.CompletionRate),
                nameof(OverviewCoverageDto.UniqueEmployeesEvaluated),
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            properties
                .Select(p => p.Name)
                .OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(decimal?),
            properties.Single(
                p => p.Name ==
                    nameof(OverviewCoverageDto.CompletionRate))
                .PropertyType);

        Assert.All(
            properties.Where(
                p => p.Name !=
                    nameof(OverviewCoverageDto.CompletionRate)),
            p => Assert.Equal(typeof(int), p.PropertyType));
    }


    // =========================================================
    // 9. PV6 hire boundary: hired strictly before the period start
    //    is counted; hired exactly on the start date is not
    // =========================================================

    [Fact]
    public async Task Coverage_Pv6HireBoundary_OnStartExcluded_DayBeforeIncluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        // StartDate = PastYear-03-01
        var hiredOnStart =
            AddEmployee(
                "Hired On Start",
                new DateTime(PastYear, 3, 1));

        var hiredDayBefore =
            AddEmployee(
                "Hired Day Before",
                new DateTime(PastYear, 2, 28));

        AddEvaluation(
            period,
            hiredDayBefore,
            EmployeeEvaluationStatus.Approved);

        var result =
            await _queries.GetOverviewCoverageAsync(
                CoverageFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        // Both employees are in E (population is period-independent
        // per D7/Q4), but only the day-before hire contributes an
        // opportunity for this period (PV6) - and only their
        // covered pair exists.
        Assert.Equal(2, data.EligibleEmployees);
        Assert.Equal(1, data.Opportunities);
        Assert.Equal(1, data.CoveredOpportunities);
        Assert.Equal(1, data.UniqueEmployeesEvaluated);
        Assert.Equal(100m, data.CompletionRate);
    }


    // =========================================================
    // 10. EF -> SQL translation guard (inspection only, no
    //     connection): inline replication of the coverage query
    //     shape - coordinator decision (option a); the P1 helpers
    //     are private and must not be edited to expose anything.
    // =========================================================

    [Fact]
    public void CoverageQueryShape_TranslatesToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to
        // translate the expression tree; no connection to any
        // database is opened. This guards the production shape
        // (Approved filter + captured periodIds + EXISTS over the
        // eligible-employee population + HireDate projection)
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

        var periodIds = new List<int> { 1, 2 };

        var eligibleEmployeesQuery =
            relationalContext.Employees
                .AsNoTracking()
                .Where(e => e.IsActive);

        var coveredQuery =
            relationalContext.EmployeeEvaluations
                .AsNoTracking()
                .Where(x =>
                    x.Status ==
                    EmployeeEvaluationStatus.Approved)
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployeesQuery.Any(e =>
                        e.Id == x.EmployeeId));

        var coveredSql =
            coveredQuery.ToQueryString();

        Assert.Contains(
            "EmployeeEvaluations",
            coveredSql,
            StringComparison.Ordinal);

        Assert.Contains(
            "EXISTS",
            coveredSql,
            StringComparison.OrdinalIgnoreCase);

        Assert.Contains(
            "IN (",
            coveredSql,
            StringComparison.OrdinalIgnoreCase);

        var hireDatesSql =
            eligibleEmployeesQuery
                .Select(e => e.HireDate)
                .ToQueryString();

        Assert.Contains(
            "HireDate",
            hireDatesSql,
            StringComparison.Ordinal);
    }
}
