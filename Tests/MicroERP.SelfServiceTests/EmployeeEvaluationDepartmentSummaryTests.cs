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
// Department Summary (Overview Group 3) - Phase B contract:
//   1. null filter -> "Report filter is required." (pinned);
//   2. Monthly without Month -> ValidatePeriodFilter failure via
//      ResolveOverviewScopeAsync, before any row query (D2), and
//      the closed-period guard (D2) rejects a missing/open/future
//      scope with the pinned ReportScope messages;
//   3. Approved-only membership (D1/Q3) across all five statuses;
//   4. population IsActive == true + global IsDeleted == false with
//      NO EmployeeStatus condition (D7/Q4): inactive and soft-
//      deleted employees drop out of the rows, OnLeave + IsActive
//      true stays in, a soft-deleted evaluation drops out too;
//   5. the department dimension is the CURRENT department of the
//      employee row - a transfer moves the aggregate;
//   6. equal-weight math (Q5): per-employee means FIRST, then the
//      mean of those means - A(80,90) + B(60) = 72.50, NEVER the
//      row-level 76.67; EvaluatedCount counts distinct employees;
//   7. one row per {DepartmentId, TemplateId} - templates are never
//      blended (Q5);
//   8. ordering: TemplateId ASC, then AverageScore DESC (nulls
//      last), DepartmentName ASC, DepartmentId ASC;
//   9. empty scope (zero in-scope evaluations) -> Success with one
//      zero-evaluation row per eligible department (P5 Option A:
//      TemplateId = 0 sentinel, EvaluatedCount = 0, null metrics -
//      never a failure, never fabricated 0);
//  10. a truthful 0 stays 0 (never converted to null, Q6.5);
//  11. contract reflection: the filter DTO exposes exactly the five
//      period selectors and the row DTO exactly the six pinned
//      fields (EvaluationRowCount omitted - Coordinator decision).
//
// P5 RESOLVED (Option A, approved 2026-11-19): eligible departments
// with zero in-scope evaluations are INCLUDED as a single row with
// TemplateId = 0 (no-template sentinel; real template ids start at
// 1), EvaluatedCount = 0, AverageScore = null, FinalRate = null;
// those rows sort AFTER all real-template sets. A truthful computed
// 0 stays 0 (never converted to null). Deactivated (IsActive ==
// false) and soft-deleted departments are excluded from the
// zero-evaluation universe by the Departments query / model-wide
// filter; an evaluated department that later deactivates still
// keeps its computed rows (data already produced is never hidden).
//
// Harness: EF InMemory, Guid-unique store per test, the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs) reused -
// never redefined here. Test names carry the Dp_ prefix to avoid
// collisions with the parallel suites.
// =========================================================
public sealed class EmployeeEvaluationDepartmentSummaryTests : IDisposable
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

    public EmployeeEvaluationDepartmentSummaryTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-dp-{Guid.NewGuid()}")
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
            AddUser("DP Evaluator");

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

    private Employee AddEmployee(
        string fullName,
        Department department,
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
            DepartmentId = department.Id,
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

    private static DepartmentSummaryFilterDto SummaryFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null)
    {
        return new DepartmentSummaryFilterDto
        {
            Year = year ?? PastYear,
            Period = period,
            Month = month,
            Quarter = quarter,
            HalfYear = halfYear,
        };
    }


    // =========================================================
    // 1. Null filter guard (pinned message, same as Coverage)
    // =========================================================

    [Fact]
    public async Task Dp_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.GetDepartmentSummaryAsync(null!);

        Assert.False(result.Success);
        Assert.Equal(
            "Report filter is required.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2. Filter validation failures (ValidatePeriodFilter via
    //     ResolveOverviewScopeAsync - before the guard)
    // =========================================================

    [Fact]
    public async Task Dp_MonthlyWithoutMonth_FailsValidation()
    {
        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter(month: null));

        Assert.False(result.Success);
        Assert.Equal(
            "Month is required for monthly reports.",
            result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 2b. Closed-periods-only guard (D2) - pinned messages fire
    //     via ResolveOverviewScopeAsync before any row query
    // =========================================================

    [Fact]
    public async Task Dp_MissingPeriod_FailsWithPinnedMessage()
    {
        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Theory]
    [InlineData(EvaluationPeriodStatus.Draft)]
    [InlineData(EvaluationPeriodStatus.Open)]
    public async Task Dp_NonClosedPeriod_FailsWithPinnedMessage(
        EvaluationPeriodStatus status)
    {
        AddPeriod(PastYear, Month, status);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task Dp_FutureClosedPeriod_FailsWithPinnedMessage()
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
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter(
                    year: firstOfNextMonth.Year,
                    month: firstOfNextMonth.Month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
        Assert.Null(result.Data);
    }


    // =========================================================
    // 3. Approved-only membership (D1/Q3) - all five statuses
    // =========================================================

    [Fact]
    public async Task Dp_OnlyApprovedEvaluationsProduceRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Draft Worker", _department),
            EmployeeEvaluationStatus.Draft,
            50m);

        AddEvaluation(
            period,
            AddEmployee("In Progress Worker", _department),
            EmployeeEvaluationStatus.InProgress,
            55m);

        AddEvaluation(
            period,
            AddEmployee("Submitted Worker", _department),
            EmployeeEvaluationStatus.Submitted,
            60m);

        AddEvaluation(
            period,
            AddEmployee("Rejected Worker", _department),
            EmployeeEvaluationStatus.Rejected,
            65m);

        AddEvaluation(
            period,
            AddEmployee("Approved Worker", _department),
            EmployeeEvaluationStatus.Approved,
            88m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var rows = result.Data!;

        // Five eligible employees, five evaluations, exactly ONE
        // Approved row survives -> one group, one counted employee.
        var row = Assert.Single(rows);

        Assert.Equal(_department.Id, row.DepartmentId);
        Assert.Equal(_department.NameEn, row.DepartmentName);
        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(88m, row.AverageScore);
        Assert.Equal(FinalRate.VeryGood, row.FinalRate);
    }


    // =========================================================
    // 4. Population eligibility (D7/Q4)
    // =========================================================

    [Fact]
    public async Task Dp_InactiveEmployee_IsExcludedFromRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Inactive Worker", _department, isActive: false),
            EmployeeEvaluationStatus.Approved,
            60m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        // The inactive employee's Approved row never enters the
        // group - neither its count nor its score dilutes the mean.
        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(80m, row.AverageScore);
    }

    [Fact]
    public async Task Dp_SoftDeletedEmployee_IsExcludedFromRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Deleted Worker", _department, isDeleted: true),
            EmployeeEvaluationStatus.Approved,
            60m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(80m, row.AverageScore);
    }

    [Fact]
    public async Task Dp_SoftDeletedEvaluation_IsExcludedFromRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Active Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        var deletedEvaluation =
            AddEvaluation(
                period,
                AddEmployee("Deleted Row Worker", _department),
                EmployeeEvaluationStatus.Approved,
                60m);

        deletedEvaluation.IsDeleted = true;
        _context.SaveChanges();

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        // Hidden by the model-wide IsDeleted == false filter.
        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(80m, row.AverageScore);
    }

    [Fact]
    public async Task Dp_OnLeaveWithIsActiveTrue_IsIncluded()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee(
                "On Leave Worker",
                _department,
                status: EmployeeStatus.OnLeave),
            EmployeeEvaluationStatus.Approved,
            77m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        // No EmployeeStatus predicate anywhere in the Overview
        // population - OnLeave + IsActive == true stays.
        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(77m, row.AverageScore);
        Assert.Equal(FinalRate.Good, row.FinalRate);
    }


    // =========================================================
    // 5. Current-department transfer
    // =========================================================

    [Fact]
    public async Task Dp_TransferredEmployee_MovesToCurrentDepartment()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var finance = AddDepartment("Finance");

        var mover =
            AddEmployee("Mover", _department);

        AddEvaluation(
            period,
            mover,
            EmployeeEvaluationStatus.Approved,
            75m);

        var before =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(before.Success, before.Message);

        Assert.Equal(2, before.Data!.Count);

        var beforeRow =
            before.Data.Single(r => r.TemplateId != 0);

        Assert.Equal(_department.Id, beforeRow.DepartmentId);
        Assert.Equal("Engineering", beforeRow.DepartmentName);
        Assert.Equal(1, beforeRow.EvaluatedCount);
        Assert.Equal(75m, beforeRow.AverageScore);

        // P5: finance has no evaluations yet -> zero-evaluation
        // row with the TemplateId 0 sentinel and null metrics.
        var financeZero =
            before.Data.Single(r => r.DepartmentId == finance.Id);

        Assert.Equal(0, financeZero.TemplateId);
        Assert.Equal(0, financeZero.EvaluatedCount);
        Assert.Null(financeZero.AverageScore);
        Assert.Null(financeZero.FinalRate);

        mover.DepartmentId = finance.Id;
        _context.SaveChanges();

        var after =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(after.Success, after.Message);

        Assert.Equal(2, after.Data!.Count);

        var afterRow =
            after.Data.Single(r => r.TemplateId != 0);

        // The department dimension is read from the CURRENT
        // employee row, so the aggregate follows the transfer and
        // never leaves a stale row behind - Engineering now gets
        // the zero-evaluation sentinel row instead.
        Assert.Equal(finance.Id, afterRow.DepartmentId);
        Assert.Equal("Finance", afterRow.DepartmentName);
        Assert.Equal(1, afterRow.EvaluatedCount);
        Assert.Equal(75m, afterRow.AverageScore);

        var engineeringZero =
            after.Data.Single(
                r => r.DepartmentId == _department.Id);

        Assert.Equal(0, engineeringZero.TemplateId);
        Assert.Equal(0, engineeringZero.EvaluatedCount);
        Assert.Null(engineeringZero.AverageScore);
        Assert.Null(engineeringZero.FinalRate);
    }


    // =========================================================
    // 6. Equal-weight math (Q5): per-employee means FIRST
    //    A(80, 90) -> 85; B(60) -> 60; mean of means = 72.50
    //    (a row-level average would wrongly produce 76.67)
    // =========================================================

    [Fact]
    public async Task Dp_EqualWeight_MeanOfEmployeeMeans_NotRowMean()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var employeeA =
            AddEmployee("Employee A", _department);

        var employeeB =
            AddEmployee("Employee B", _department);

        AddEvaluation(
            period,
            employeeA,
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            employeeA,
            EmployeeEvaluationStatus.Approved,
            90m);

        AddEvaluation(
            period,
            employeeB,
            EmployeeEvaluationStatus.Approved,
            60m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.Equal(2, row.EvaluatedCount);
        Assert.Equal(72.50m, row.AverageScore);
        Assert.NotEqual(76.67m, row.AverageScore);
        Assert.Equal(FinalRate.Good, row.FinalRate);
    }


    // =========================================================
    // 7. Multi-template: one row per {DepartmentId, TemplateId}
    // =========================================================

    [Fact]
    public async Task Dp_MultipleTemplates_ProduceSeparateRows()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var templateTwoId =
            AddTemplate();

        Assert.True(
            _templateId < templateTwoId,
            "Seeded templates must receive increasing keys.");

        AddEvaluation(
            period,
            AddEmployee("Template One Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Template Two Worker", _department),
            EmployeeEvaluationStatus.Approved,
            90m,
            templateId: templateTwoId);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var rows = result.Data!;

        Assert.Equal(2, rows.Count);

        // Never blended: two rows of the same department, each with
        // its own template-scoped count and score, TemplateId ASC.
        Assert.Equal(_templateId, rows[0].TemplateId);
        Assert.Equal(_department.Id, rows[0].DepartmentId);
        Assert.Equal(1, rows[0].EvaluatedCount);
        Assert.Equal(80m, rows[0].AverageScore);

        Assert.Equal(templateTwoId, rows[1].TemplateId);
        Assert.Equal(_department.Id, rows[1].DepartmentId);
        Assert.Equal(1, rows[1].EvaluatedCount);
        Assert.Equal(90m, rows[1].AverageScore);
    }


    // =========================================================
    // 8. Distinct-employee counting: the same employee twice in the
    //    period counts ONCE, but both rows still feed that
    //    employee's mean before the department mean is taken.
    // =========================================================

    [Fact]
    public async Task Dp_DistinctEmployee_CountedOnceButBothRowsFeedTheMean()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var worker =
            AddEmployee("Repeat Worker", _department);

        AddEvaluation(
            period,
            worker,
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            period,
            worker,
            EmployeeEvaluationStatus.Approved,
            90m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.Equal(1, row.EvaluatedCount);
        Assert.Equal(80.00m, row.AverageScore);
        Assert.Equal(FinalRate.VeryGood, row.FinalRate);
    }


    // =========================================================
    // 9. Ordering: TemplateId ASC (group level), then inside each
    //    template set AverageScore DESC (nulls last), DepartmentName
    //    ASC, DepartmentId ASC for ties.
    // =========================================================

    [Fact]
    public async Task Dp_Ordering_TemplateThenScoreThenNameThenId()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var alpha = AddDepartment("Alpha");
        var beta = AddDepartment("Beta");
        var gamma = AddDepartment("Gamma");
        var opsOne = AddDepartment("Ops");
        var opsTwo = AddDepartment("Ops");

        var templateTwoId =
            AddTemplate();

        AddEvaluation(
            period,
            AddEmployee("Alpha Worker", alpha),
            EmployeeEvaluationStatus.Approved,
            70m);

        AddEvaluation(
            period,
            AddEmployee("Beta Worker", beta),
            EmployeeEvaluationStatus.Approved,
            90m);

        AddEvaluation(
            period,
            AddEmployee("Gamma Worker", gamma),
            EmployeeEvaluationStatus.Approved,
            80m);

        AddEvaluation(
            period,
            AddEmployee("Ops Worker One", opsOne),
            EmployeeEvaluationStatus.Approved,
            85m);

        AddEvaluation(
            period,
            AddEmployee("Ops Worker Two", opsTwo),
            EmployeeEvaluationStatus.Approved,
            85m);

        // Same department, second template - must sort into its own
        // template set even with the highest score of all.
        AddEvaluation(
            period,
            AddEmployee("Alpha Second Template Worker", alpha),
            EmployeeEvaluationStatus.Approved,
            95m,
            templateId: templateTwoId);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var rows = result.Data!;

        // 6 evaluated rows + the ctor-seeded Engineering department
        // (no evaluations here) as a P5 zero-evaluation row.
        Assert.Equal(7, rows.Count);

        // TemplateId ASC: the 95.00 row of template 2 sorts AFTER
        // every row of the default template.
        Assert.All(
            rows.Take(5),
            row => Assert.Equal(_templateId, row.TemplateId));
        Assert.Equal(templateTwoId, rows[5].TemplateId);
        Assert.Equal(alpha.Id, rows[5].DepartmentId);
        Assert.Equal(95m, rows[5].AverageScore);

        // Inside the first template set: score DESC ...
        Assert.Equal(
            new[] { 90m, 85m, 85m, 80m, 70m },
            rows.Take(5).Select(r => r.AverageScore!.Value).ToArray());

        Assert.Equal("Beta", rows[0].DepartmentName);

        // ... equal-score ties broken by DepartmentName ASC ...
        Assert.Equal("Ops", rows[1].DepartmentName);
        Assert.Equal("Ops", rows[2].DepartmentName);

        // ... and identical names by DepartmentId ASC.
        Assert.True(
            rows[1].DepartmentId < rows[2].DepartmentId,
            "Equal scores and equal names must fall back to " +
            "ascending DepartmentId.");

        Assert.Equal("Gamma", rows[3].DepartmentName);
        Assert.Equal("Alpha", rows[4].DepartmentName);

        // Per-template sets never interleave.
        Assert.Equal(
            1,
            rows.Count(r => r.TemplateId == templateTwoId));

        // P5: the TemplateId == 0 (no-template) set sorts LAST.
        var zeroRow = rows[6];

        Assert.Equal(0, zeroRow.TemplateId);
        Assert.Equal(_department.Id, zeroRow.DepartmentId);
        Assert.Equal(0, zeroRow.EvaluatedCount);
        Assert.Null(zeroRow.AverageScore);
        Assert.Null(zeroRow.FinalRate);
    }


    // =========================================================
    // 10. Empty scope (zero in-scope evaluations) -> Success with a
    //     zero-evaluation row per eligible department (P5 Option A:
    //     TemplateId 0 sentinel, null metrics - never a failure,
    //     never fabricated 0)
    // =========================================================

    [Fact]
    public async Task Dp_EmptyScope_ReturnsEligibleDepartmentWithNullMetrics()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEmployee("Active Worker", _department);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.Equal(_department.Id, row.DepartmentId);
        Assert.Equal(_department.NameEn, row.DepartmentName);
        Assert.Equal(0, row.TemplateId);
        Assert.Equal(0, row.EvaluatedCount);
        Assert.Null(row.AverageScore);
        Assert.Null(row.FinalRate);
    }


    // =========================================================
    // 11. A truthful 0 stays 0 - never converted to null (Q6.5)
    // =========================================================

    [Fact]
    public async Task Dp_ZeroTotalScore_StaysZeroNotNull()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        AddEvaluation(
            period,
            AddEmployee("Zero Worker", _department),
            EmployeeEvaluationStatus.Approved,
            0m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.True(
            row.AverageScore.HasValue,
            "A real 0 score must surface as 0, never as null.");
        Assert.Equal(0m, row.AverageScore!.Value);
        Assert.Equal(FinalRate.Poor, row.FinalRate);
    }


    // =========================================================
    // 11b. P5 Option A - zero-evaluation departments
    // =========================================================

    [Fact]
    public async Task Dp_ZeroEvaluationDepartment_AppearsAlongsideEvaluatedDepartment()
    {
        var period =
            AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var support = AddDepartment("Support");

        AddEvaluation(
            period,
            AddEmployee("Engineering Worker", _department),
            EmployeeEvaluationStatus.Approved,
            80m);

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var rows = result.Data!;

        Assert.Equal(2, rows.Count);

        var evaluated =
            rows.Single(r => r.TemplateId != 0);

        Assert.Equal(_department.Id, evaluated.DepartmentId);
        Assert.Equal(1, evaluated.EvaluatedCount);
        Assert.Equal(80m, evaluated.AverageScore);

        var zero =
            rows.Single(r => r.TemplateId == 0);

        Assert.Equal(support.Id, zero.DepartmentId);
        Assert.Equal("Support", zero.DepartmentName);
        Assert.Equal(0, zero.EvaluatedCount);
        Assert.Null(zero.AverageScore);
        Assert.Null(zero.FinalRate);

        // The real-template set always precedes the sentinel set.
        Assert.True(
            rows.IndexOf(evaluated) < rows.IndexOf(zero),
            "TemplateId 0 rows must sort after real-template rows.");
    }

    [Fact]
    public async Task Dp_NoEvaluationsAnywhere_ReturnsAllEligibleDepartmentsWithNullMetrics()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var support = AddDepartment("Support");

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var rows = result.Data!;

        // Both eligible departments (Engineering from the ctor +
        // Support) surface with the zero-evaluation sentinel.
        Assert.Equal(2, rows.Count);
        Assert.All(
            rows,
            r =>
            {
                Assert.Equal(0, r.TemplateId);
                Assert.Equal(0, r.EvaluatedCount);
                Assert.Null(r.AverageScore);
                Assert.Null(r.FinalRate);
            });

        Assert.Equal(
            new[] { _department.Id, support.Id }.OrderBy(x => x),
            rows.Select(r => r.DepartmentId).OrderBy(x => x));
    }

    [Fact]
    public async Task Dp_DeactivatedDepartment_IsExcludedFromZeroEvaluationRows()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var support = AddDepartment("Support");

        // Audit rules force IsActive = true on insert - flip after
        // the row exists (same pattern as the Employee helper).
        support.IsActive = false;
        _context.SaveChanges();

        var result =
            await _queries.GetDepartmentSummaryAsync(
                SummaryFilter());

        Assert.True(result.Success, result.Message);

        var row = Assert.Single(result.Data!);

        Assert.Equal(_department.Id, row.DepartmentId);
        Assert.Equal(0, row.TemplateId);
        Assert.Equal(0, row.EvaluatedCount);
        Assert.Null(row.AverageScore);
        Assert.Null(row.FinalRate);

        Assert.DoesNotContain(
            result.Data!,
            r => r.DepartmentId == support.Id);
    }


    // =========================================================
    // 12. Contract reflection - exact DTO shapes
    // =========================================================

    [Fact]
    public void DpFilterDto_ExposesExactlyTheFivePeriodSelectors()
    {
        var names =
            typeof(DepartmentSummaryFilterDto)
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
                n.Contains("Status", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(
            names,
            n =>
                n.Contains("TemplateId", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("DepartmentId", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Page", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Size", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            typeof(int),
            typeof(DepartmentSummaryFilterDto)
                .GetProperty(nameof(DepartmentSummaryFilterDto.Year))!
                .PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            typeof(DepartmentSummaryFilterDto)
                .GetProperty(nameof(DepartmentSummaryFilterDto.Period))!
                .PropertyType);

        Assert.Equal(
            EvaluationReportPeriod.Monthly,
            new DepartmentSummaryFilterDto().Period);
    }

    [Fact]
    public void DpRowDto_ExposesExactlyTheSixPinnedFields()
    {
        var properties =
            typeof(DepartmentSummaryRowDto)
                .GetProperties();

        var expected =
            new[]
            {
                nameof(DepartmentSummaryRowDto.DepartmentId),
                nameof(DepartmentSummaryRowDto.DepartmentName),
                nameof(DepartmentSummaryRowDto.TemplateId),
                nameof(DepartmentSummaryRowDto.EvaluatedCount),
                nameof(DepartmentSummaryRowDto.AverageScore),
                nameof(DepartmentSummaryRowDto.FinalRate),
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            properties
                .Select(p => p.Name)
                .OrderBy(x => x, StringComparer.Ordinal));

        // EvaluationRowCount is omitted (Coordinator decision).
        Assert.DoesNotContain(
            properties,
            p => p.Name == "EvaluationRowCount");

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.DepartmentId))
                .PropertyType);

        Assert.Equal(
            typeof(string),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.DepartmentName))
                .PropertyType);

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.TemplateId))
                .PropertyType);

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.EvaluatedCount))
                .PropertyType);

        Assert.Equal(
            typeof(decimal?),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.AverageScore))
                .PropertyType);

        Assert.Equal(
            typeof(FinalRate?),
            properties.Single(
                p => p.Name == nameof(DepartmentSummaryRowDto.FinalRate))
            .PropertyType);
    }


    // =========================================================
    // 13. EF -> SQL translation guard (inspection only, no
    //     connection): inline replication of the department
    //     summary materialization shape - the P1 helpers are
    //     private and must not be edited to expose anything
    //     (design R12 / Coverage pattern).
    // =========================================================

    [Fact]
    public void DpQueryShape_TranslatesToRelationalSql_WithoutConnecting()
    {
        // ToQueryString() only asks the SqlServer provider to
        // translate the expression tree; no connection to any
        // database is opened. This guards the production shape
        // (Approved filter + captured periodIds + EXISTS over the
        // eligible-employee population + department projection)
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

        var materializedQuery =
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
                    x.Employee.DepartmentId,

                    DepartmentName =
                        x.Employee.Department.NameEn,

                    x.TemplateId,
                    x.EmployeeId,
                    x.TotalScore
                });

        var sql =
            materializedQuery.ToQueryString();

        Assert.Contains(
            "EmployeeEvaluations",
            sql,
            StringComparison.Ordinal);
    }
}
