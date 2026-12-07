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
// Summary KPIs (Overview Group 1 - design §5 / §1.7):
//   1. equal-weight proof: per-employee averages first, so
//      A(90,90,90) + B(60) -> 75.00, NEVER the raw row average
//      82.50; KPI-2 row count 4 and KPI-3 distinct 2 stay
//      separate from KPI-1 (Q5);
//   2. per-template split (Q5/P13): one TemplateAverages entry
//      per template, never one blended cross-template value;
//   3. population (D7/Q4): IsActive == false excluded,
//      EmployeeStatus.OnLeave + IsActive == true included, the
//      model-wide IsDeleted == false filter removes soft-deleted
//      evaluations; NO EmployeeStatus condition anywhere;
//   4. Approved-only (D1/Q3): Draft/InProgress/Submitted/
//      Rejected rows never touch any KPI;
//   5. closed-scope guard: the three ReportScope.cs messages are
//      pinned byte-identically and fail before any payload;
//   6. empty valid scope (Q6.5): EMPTY TemplateAverages (never a
//      0 entry) + truthful counts 0;
//   7. rounding (R6): Math.Round ToEven at 2dp pinned - per-
//      employee mean 84.425 -> 84.42, not 84.43;
//   8. D5 contract: OverviewSummaryFilterDto exposes no From/To/
//      Date-style properties (and no paging/Status);
//   9. unknown narrowing selectors -> "Template not found." /
//      "Department not found.";
//  10. multi-month single employee: the per-employee average
//      across months is proven BEFORE the org-level average
//      (70/80 -> 75.00);
//  11. PV9: a soft-deleted template still resolves its ORIGINAL
//      name (IgnoreQueryFilters scoped to the label lookup only).
// Harness: EF InMemory, Guid-unique store per test, the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs:141) reused -
// never redefined here. Test names carry the Sum_ prefix to avoid
// collisions with the parallel suites.
// =========================================================
public sealed class EmployeeEvaluationOverviewSummaryTests : IDisposable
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

    private readonly string _templateName;

    public EmployeeEvaluationOverviewSummaryTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-summary-{Guid.NewGuid()}")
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
            AddUser("Summary Evaluator");

        _templateName =
            "Summary Template " +
            Guid.NewGuid().ToString("N")[..8];

        _templateId =
            AddTemplate(_templateName);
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

    private int AddTemplate(string name)
    {
        var template = new EvaluationTemplate
        {
            Name = name,
        };

        _context.EvaluationTemplates.Add(template);
        _context.SaveChanges();

        return template.Id;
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

    private EmployeeEvaluation AddEvaluation(
        EvaluationPeriod period,
        Employee employee,
        EmployeeEvaluationStatus status,
        decimal totalScore = 85m,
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
            FinalRate = FinalRate.Good,
            Status = status,
        };

        _context.EmployeeEvaluations.Add(evaluation);
        _context.SaveChanges();

        return evaluation;
    }

    private static OverviewSummaryFilterDto SummaryFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null,
        int? templateId = null,
        int? departmentId = null)
    {
        return new OverviewSummaryFilterDto
        {
            Year = year ?? PastYear,
            Period = period,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
            TemplateId = templateId,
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


    // =========================================================
    // 1. Null filter guard (pinned message, same as Coverage)
    // =========================================================

    [Fact]
    public async Task Sum_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetOverviewSummaryAsync(null!);

        Assert.False(result.Success);
        Assert.Equal(
            "Report filter is required.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2. Equal-weight proof (design §5 §1.7 item 1):
    //    Alice 90/90/90 across three months, Bob 60 once ->
    //    Round(mean(90, 60), 2) = 75.00, NOT the raw row average
    //    82.50; KPI-2 = 4 rows, KPI-3 = 2 distinct employees.
    // =========================================================

    [Fact]
    public async Task Sum_EqualWeightProof_Returns75Not82_50()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var periodThree =
            AddPeriod(PastYear, 3, EvaluationPeriodStatus.Closed);

        var alice = AddEmployee("Alice");
        var bob = AddEmployee("Bob");

        AddEvaluation(periodOne, alice, EmployeeEvaluationStatus.Approved, 90m);
        AddEvaluation(periodTwo, alice, EmployeeEvaluationStatus.Approved, 90m);
        AddEvaluation(periodThree, alice, EmployeeEvaluationStatus.Approved, 90m);
        AddEvaluation(periodOne, bob, EmployeeEvaluationStatus.Approved, 60m);

        // Quarterly Q1 covers months 1-3; all three exist Closed.
        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        Assert.Equal(_templateId, entry.TemplateId);
        Assert.Equal(_templateName, entry.TemplateName);
        Assert.Equal(75.00m, entry.AverageScore);

        // The row-weighted average of 82.50 is exactly what the
        // equal-weight rule forbids (Q5).
        Assert.NotEqual(82.50m, entry.AverageScore);

        Assert.Equal(4, data.TotalEvaluations);
        Assert.Equal(2, data.EvaluatedEmployees);
    }


    // =========================================================
    // 3. Per-template split (Q5/P13): two templates in scope ->
    //    two separate entries, each equal-weight WITHIN its own
    //    template; never one blended cross-template value.
    // =========================================================

    [Fact]
    public async Task Sum_MultiTemplate_ReturnsOneEntryPerTemplate_NoBlendedValue()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var secondName =
            "Second Template " +
            Guid.NewGuid().ToString("N")[..8];

        var templateTwoId =
            AddTemplate(secondName);

        var alice = AddEmployee("Alice");
        var bob = AddEmployee("Bob");

        AddEvaluation(
            period,
            alice,
            EmployeeEvaluationStatus.Approved,
            90m,
            _templateId);

        AddEvaluation(
            period,
            bob,
            EmployeeEvaluationStatus.Approved,
            60m,
            templateTwoId);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.Equal(2, data.TemplateAverages.Count);

        var first =
            data.TemplateAverages
                .Single(a => a.TemplateId == _templateId);

        var second =
            data.TemplateAverages
                .Single(a => a.TemplateId == templateTwoId);

        Assert.Equal(_templateName, first.TemplateName);
        Assert.Equal(90.00m, first.AverageScore);

        Assert.Equal(secondName, second.TemplateName);
        Assert.Equal(60.00m, second.AverageScore);

        // No single blended 75.00 cross-template entry exists.
        Assert.DoesNotContain(
            data.TemplateAverages,
            a => a.AverageScore == 75.00m);

        Assert.Equal(2, data.TotalEvaluations);
        Assert.Equal(2, data.EvaluatedEmployees);
    }


    // =========================================================
    // 4. Population (D7/Q4): IsActive == false excluded,
    //    OnLeave + IsActive == true included, soft-deleted
    //    evaluation removed by the global filter. The expected
    //    25.00 pins all three: including the inactive row would
    //    give 20.00, including the deleted row 42.50.
    // =========================================================

    [Fact]
    public async Task Sum_Population_InactiveAndSoftDeletedOut_OnLeaveIn()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var inactive =
            AddEmployee("Inactive Worker", isActive: false);

        var onLeave =
            AddEmployee(
                "On Leave Worker",
                status: EmployeeStatus.OnLeave);

        var active =
            AddEmployee("Active Worker");

        AddEvaluation(
            periodOne,
            inactive,
            EmployeeEvaluationStatus.Approved,
            10m);

        AddEvaluation(
            periodOne,
            onLeave,
            EmployeeEvaluationStatus.Approved,
            20m);

        AddEvaluation(
            periodOne,
            active,
            EmployeeEvaluationStatus.Approved,
            30m);

        var deletedEvaluation =
            AddEvaluation(
                periodTwo,
                active,
                EmployeeEvaluationStatus.Approved,
                100m);

        deletedEvaluation.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        // Only OnLeave(20) and Active(30) remain in scope.
        Assert.Equal(25.00m, entry.AverageScore);
        Assert.Equal(2, data.TotalEvaluations);
        Assert.Equal(2, data.EvaluatedEmployees);
    }


    // =========================================================
    // 5. Approved-only (D1/Q3): Draft/InProgress/Submitted/
    //    Rejected rows never affect any KPI.
    // =========================================================

    [Fact]
    public async Task Sum_ApprovedOnly_NonApprovedStatusesNeverAffectKpis()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker"),
            EmployeeEvaluationStatus.Draft,
            10m);

        AddEvaluation(
            period,
            AddEmployee("In Progress Worker"),
            EmployeeEvaluationStatus.InProgress,
            20m);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker"),
            EmployeeEvaluationStatus.Submitted,
            30m);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker"),
            EmployeeEvaluationStatus.Rejected,
            40m);

        AddEvaluation(
            period,
            AddEmployee("Approved Worker"),
            EmployeeEvaluationStatus.Approved,
            80m);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        Assert.Equal(80.00m, entry.AverageScore);
        Assert.Equal(1, data.TotalEvaluations);
        Assert.Equal(1, data.EvaluatedEmployees);
    }


    // =========================================================
    // 6. Closed-scope guard - the three ReportScope.cs messages
    //    pinned byte-identically, no KPI payload on failure.
    // =========================================================

    [Fact]
    public async Task Sum_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Sum_NonClosedPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Sum_FutureClosedPeriod_FailsWithPinnedMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(year, month: month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 7. Empty valid scope (Q6.5): EMPTY TemplateAverages - never
    //    a 0-valued average entry - plus truthful counts 0.
    // =========================================================

    [Fact]
    public async Task Sum_EmptyValidScope_ReturnsEmptyAveragesAndZeroCounts()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee("Nobody Evaluated");

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        Assert.NotNull(data.TemplateAverages);
        Assert.Empty(data.TemplateAverages);
        Assert.DoesNotContain(
            data.TemplateAverages,
            a => a.AverageScore == 0m);

        Assert.Equal(0, data.TotalEvaluations);
        Assert.Equal(0, data.EvaluatedEmployees);
    }


    // =========================================================
    // 8. Rounding (R6): Math.Round default ToEven at 2dp - the
    //    per-employee mean of 84.42 and 84.43 is exactly 84.425,
    //    which ToEven rounds DOWN to 84.42 (AwayFromZero would
    //    give 84.43).
    // =========================================================

    [Fact]
    public async Task Sum_Rounding_BankersToEvenAtTwoDecimals()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var worker = AddEmployee("Rounding Worker");

        AddEvaluation(
            periodOne,
            worker,
            EmployeeEvaluationStatus.Approved,
            84.42m);

        AddEvaluation(
            periodTwo,
            worker,
            EmployeeEvaluationStatus.Approved,
            84.43m);

        // Document the pinned midpoint semantics explicitly.
        Assert.Equal(84.42m, Math.Round(84.425m, 2));
        Assert.NotEqual(84.43m, Math.Round(84.425m, 2));

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var entry =
            Assert.Single(result.Data!.TemplateAverages);

        Assert.Equal(84.42m, entry.AverageScore);
        Assert.NotEqual(84.43m, entry.AverageScore);
    }


    // =========================================================
    // 9. D5 contract: no From/To/Date-style (or paging/Status)
    //    properties on the filter DTO - reflection pin.
    // =========================================================

    [Fact]
    public void Sum_FilterDto_ExposesNoDateRangeOrPagingProperties()
    {
        var names =
            typeof(OverviewSummaryFilterDto)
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
                n.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Status", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(OverviewSummaryFilterDto)
                .GetProperty(nameof(OverviewSummaryFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(OverviewSummaryFilterDto)
                .GetProperty(nameof(OverviewSummaryFilterDto.Period))!
                .PropertyType);

        Assert.Equal(
            typeof(int?),
            typeof(OverviewSummaryFilterDto)
                .GetProperty(nameof(OverviewSummaryFilterDto.TemplateId))!
                .PropertyType);

        Assert.Equal(
            typeof(int?),
            typeof(OverviewSummaryFilterDto)
                .GetProperty(nameof(OverviewSummaryFilterDto.DepartmentId))!
                .PropertyType);

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new OverviewSummaryFilterDto().Period);
    }


    // =========================================================
    // 10. Unknown narrowing selectors -> pinned not-found
    //     messages (pattern TopLowReportQueries.cs:84-98).
    // =========================================================

    [Fact]
    public async Task Sum_UnknownTemplateId_FailsWithPinnedMessage()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(templateId: 999999));

        Assert.False(result.Success);
        Assert.Equal("Template not found.", result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Sum_UnknownDepartmentId_FailsWithPinnedMessage()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(departmentId: 999999));

        Assert.False(result.Success);
        Assert.Equal("Department not found.", result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 11. Multi-month single employee: the per-employee average
    //     across months (70/80 -> 75.00) is computed BEFORE the
    //     org-level average, which then sees exactly one value.
    // =========================================================

    [Fact]
    public async Task Sum_MultiMonthSingleEmployee_PerEmployeeAverageBeforeOrgAverage()
    {
        var periodOne =
            AddPeriod(PastYear, 1, EvaluationPeriodStatus.Closed);

        var periodTwo =
            AddPeriod(PastYear, 2, EvaluationPeriodStatus.Closed);

        var worker = AddEmployee("Multi Month Worker");

        AddEvaluation(
            periodOne,
            worker,
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            periodTwo,
            worker,
            EmployeeEvaluationStatus.Approved,
            80m);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: null,
                    quarter: 1));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        // Round(mean(70, 80), 2) = 75.00 - a single employee
        // contributes exactly one equal-weight value.
        Assert.Equal(75.00m, entry.AverageScore);
        Assert.Equal(2, data.TotalEvaluations);
        Assert.Equal(1, data.EvaluatedEmployees);
    }


    // =========================================================
    // 12. Optional narrowing selectors (positive paths)
    // =========================================================

    [Fact]
    public async Task Sum_TemplateIdFilter_NarrowsScopeToOneTemplate()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var secondName =
            "Second Template " +
            Guid.NewGuid().ToString("N")[..8];

        var templateTwoId =
            AddTemplate(secondName);

        AddEvaluation(
            period,
            AddEmployee("Alice"),
            EmployeeEvaluationStatus.Approved,
            90m,
            _templateId);

        AddEvaluation(
            period,
            AddEmployee("Bob"),
            EmployeeEvaluationStatus.Approved,
            60m,
            templateTwoId);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(templateId: _templateId));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        Assert.Equal(_templateId, entry.TemplateId);
        Assert.Equal(90.00m, entry.AverageScore);
        Assert.Equal(1, data.TotalEvaluations);
        Assert.Equal(1, data.EvaluatedEmployees);
    }

    [Fact]
    public async Task Sum_DepartmentIdFilter_NarrowsScopeToOneDepartment()
    {
        var otherDepartment =
            AddDepartment("Operations");

        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee(
                "In Department",
                department: _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee(
                "Out Department",
                department: otherDepartment),
            EmployeeEvaluationStatus.Approved,
            20m);

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter(departmentId: _department.Id));

        Assert.True(result.Success, result.Message);

        var data = result.Data!;

        var entry = Assert.Single(data.TemplateAverages);

        Assert.Equal(80.00m, entry.AverageScore);
        Assert.Equal(1, data.TotalEvaluations);
        Assert.Equal(1, data.EvaluatedEmployees);
    }


    // =========================================================
    // 13. PV9 display-original-name: a soft-deleted template
    //     still resolves its ORIGINAL name through the
    //     IgnoreQueryFilters label lookup; its evaluations stay
    //     in scope (the E4 trap - no Template join on the row
    //     query).
    // =========================================================

    [Fact]
    public async Task Sum_SoftDeletedTemplate_ResolvesOriginalNameAndKeepsRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var legacyName =
            "Legacy Metrics " +
            Guid.NewGuid().ToString("N")[..8];

        var legacyTemplateId =
            AddTemplate(legacyName);

        AddEvaluation(
            period,
            AddEmployee("Legacy Worker"),
            EmployeeEvaluationStatus.Approved,
            85m,
            legacyTemplateId);

        var template =
            _context.EvaluationTemplates
                .Single(t => t.Id == legacyTemplateId);

        template.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetOverviewSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var entry =
            Assert.Single(result.Data!.TemplateAverages);

        Assert.Equal(legacyTemplateId, entry.TemplateId);
        Assert.Equal(legacyName, entry.TemplateName);
        Assert.Equal(85.00m, entry.AverageScore);
        Assert.Equal(1, result.Data!.TotalEvaluations);
        Assert.Equal(1, result.Data!.EvaluatedEmployees);
    }
}
