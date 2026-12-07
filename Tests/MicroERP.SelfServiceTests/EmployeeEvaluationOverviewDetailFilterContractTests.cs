using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Overview Detail (Group 7) - FILTER CONTRACT tests for the
// P14-independent Window 3 slice (2026-11-19). P14 (detail row
// granularity) is BLOCKED - Awaiting Explicit User Decision,
// user chose Option 3 - Keep blocked, so this file pins ONLY:
//   1. D5 contract: OverviewDetailFilterDto exposes ZERO
//      From/To date-range properties;
//   2. exact property pin (names, types, defaults:
//      PageNumber=1, PageSize=20, Period=Monthly);
//   3. no Status and no EmployeeStatus properties;
//   4. validation order + exact failure strings:
//      null filter -> "Report filter is required."; unknown
//      TemplateId -> "Template not found."; unknown DepartmentId
//      -> "Department not found."; period narrowing via
//      ValidatePeriodFilter and the closed-period guard via
//      ResolveOverviewScopeAsync -> the pinned ReportScope
//      message set (ReportScope.cs:50/:56/:65) and the pinned
//      ValidatePeriodFilter strings (EmployeeEvaluationQueries.cs);
//   5. valid closed scope (with zero data rows) -> Success -
//      validation never requires evaluation rows.
// NO Row DTO, projection, TotalScore, PeriodLabel, TotalCount,
// paging execution, public detail query method, interface or
// controller change is asserted here - all blocked by P14.
// Harness: EF Core InMemory with a Guid-unique store per test
// instance (never SQL Server/localdb), the existing
// FakeCurrentUser (AttendanceCorrectionPhase2Tests.cs:141)
// reused - never redefined here.
// =========================================================
public sealed class EmployeeEvaluationOverviewDetailFilterContractTests : IDisposable
{
    private static readonly int PastYear =
        DateTime.Today.Year - 1;

    private const int Month = 3;

    private const string RequiredMessage =
        "Report filter is required.";

    private const string TemplateNotFoundMessage =
        "Template not found.";

    private const string DepartmentNotFoundMessage =
        "Department not found.";

    private const string MissingPeriodMessage =
        "No evaluation period exists for the requested scope. Only closed evaluation periods are available for reports.";

    private const string NotClosedMessage =
        "The requested scope includes an evaluation period that is not closed. Only closed evaluation periods are available for reports.";

    private const string FutureMessage =
        "Future evaluation periods cannot be used for reports.";

    // ValidatePeriodFilter pins (EmployeeEvaluationQueries.cs
    // ValidatePeriodFilter - read from source, never invented).
    private const string MonthlyWithoutMonthMessage =
        "Month is required for monthly reports.";

    private const string MonthWithQuarterlyMessage =
        "Month must be empty for quarterly reports.";

    private readonly ApplicationDbContext _context;

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationOverviewDetailFilterContractTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-overview-detail-filter-{Guid.NewGuid()}")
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

    private static OverviewDetailFilterDto DetailFilter(
        int? year = null,
        EvaluationReportPeriod period =
            EvaluationReportPeriod.Monthly,
        int? month = Month,
        int? quarter = null,
        int? halfYear = null,
        int? templateId = null,
        int? departmentId = null)
    {
        return new OverviewDetailFilterDto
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
    // 1. D5 contract reflection: ZERO From/To date-range
    //    properties (D5: no custom From-To date fields in any
    //    filter/DTO)
    // =========================================================

    [Fact]
    public void DetailFilterDto_D5Contract_ExposesNoFromToDateRangeProperties()
    {
        var dateRangeProperties =
            typeof(OverviewDetailFilterDto)
                .GetProperties()
                .Where(p =>
                    p.Name.Contains(
                        "From",
                        StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Contains(
                        "To",
                        StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Name)
                .ToArray();

        Assert.Empty(dateRangeProperties);
    }


    // =========================================================
    // 2. Exact property pin: names, types and defaults
    //    (provisional section 7.2 filter shape)
    // =========================================================

    [Fact]
    public void DetailFilterDto_ExposesExactlyTheProvisionalSection72Shape()
    {
        var properties =
            typeof(OverviewDetailFilterDto)
                .GetProperties();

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
                "PageNumber",
                "PageSize",
            };

        Assert.Equal(
            expected.OrderBy(x => x, StringComparer.Ordinal),
            properties
                .Select(p => p.Name)
                .OrderBy(x => x, StringComparer.Ordinal));

        Assert.Equal(
            typeof(int),
            properties.Single(
                p => p.Name == "Year").PropertyType);

        Assert.Equal(
            typeof(EvaluationReportPeriod),
            properties.Single(
                p => p.Name == "Period").PropertyType);

        Assert.All(
            properties.Where(p =>
                p.Name is "Month" or
                    "Quarter" or
                    "HalfYear" or
                    "TemplateId" or
                    "DepartmentId"),
            p => Assert.Equal(typeof(int?), p.PropertyType));

        Assert.All(
            properties.Where(p =>
                p.Name is "PageNumber" or "PageSize"),
            p => Assert.Equal(typeof(int), p.PropertyType));

        var filter = new OverviewDetailFilterDto();

        Assert.Equal(EvaluationReportPeriod.Monthly, filter.Period);
        Assert.Equal(1, filter.PageNumber);
        Assert.Equal(20, filter.PageSize);
        Assert.Equal(0, filter.Year);
        Assert.Null(filter.Month);
        Assert.Null(filter.Quarter);
        Assert.Null(filter.HalfYear);
        Assert.Null(filter.TemplateId);
        Assert.Null(filter.DepartmentId);
    }


    // =========================================================
    // 3. No Status / EmployeeStatus on the filter
    // =========================================================

    [Fact]
    public void DetailFilterDto_ExposesNoStatusOrEmployeeStatusProperties()
    {
        var names =
            typeof(OverviewDetailFilterDto)
                .GetProperties()
                .Select(p => p.Name)
                .ToArray();

        Assert.DoesNotContain(
            names,
            n => n.Contains(
                "Status",
                StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(
            names,
            n => n.Contains(
                "EmployeeStatus",
                StringComparison.OrdinalIgnoreCase));
    }


    // =========================================================
    // 4. Validation order: null filter
    // =========================================================

    [Fact]
    public async Task Validation_NullFilter_FailsWithRequiredMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                null!);

        Assert.False(result.Success);
        Assert.Equal(RequiredMessage, result.Message);
    }


    // =========================================================
    // 5. Validation order: unknown TemplateId fires BEFORE the
    //    closed-period guard (no period row is seeded, so a
    //    scope failure would surface if the order were wrong)
    // =========================================================

    [Fact]
    public async Task Validation_UnknownTemplateId_FailsWithTemplateNotFoundMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(templateId: 999999));

        Assert.False(result.Success);
        Assert.Equal(TemplateNotFoundMessage, result.Message);
    }


    // =========================================================
    // 6. Validation order: unknown DepartmentId
    // =========================================================

    [Fact]
    public async Task Validation_UnknownDepartmentId_FailsWithDepartmentNotFoundMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(departmentId: 999999));

        Assert.False(result.Success);
        Assert.Equal(DepartmentNotFoundMessage, result.Message);
    }


    // =========================================================
    // 7. Valid closed scope -> Success (guard wiring)
    // =========================================================

    [Fact]
    public async Task Validation_ValidClosedScope_ReturnsSuccess()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter());

        Assert.True(result.Success, result.Message);
    }


    // =========================================================
    // 8. Empty valid scope -> Success: validation never
    //    requires data rows (zero employees, zero evaluations)
    // =========================================================

    [Fact]
    public async Task Validation_EmptyValidScopeWithoutAnyDataRows_ReturnsSuccess()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        Assert.Equal(0, _context.Employees.Count());
        Assert.Equal(0, _context.EmployeeEvaluations.Count());

        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter());

        Assert.True(result.Success, result.Message);

        Assert.Equal(0, _context.Employees.Count());
        Assert.Equal(0, _context.EmployeeEvaluations.Count());
    }


    // =========================================================
    // 9. Existing TemplateId + DepartmentId on a valid closed
    //    scope -> Success (positive path of both existence
    //    checks)
    // =========================================================

    [Fact]
    public async Task Validation_ExistingTemplateAndDepartmentOnClosedScope_ReturnsSuccess()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Closed);

        var templateId = AddTemplate();
        var departmentId = AddDepartment("Engineering").Id;

        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(
                    templateId: templateId,
                    departmentId: departmentId));

        Assert.True(result.Success, result.Message);
    }


    // =========================================================
    // 10. Closed-period guard: scope with no period row
    // =========================================================

    [Fact]
    public async Task Validation_MissingPeriodScope_FailsWithPinnedMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
    }


    // =========================================================
    // 11. Closed-period guard: not-closed (Open) scope
    // =========================================================

    [Fact]
    public async Task Validation_OpenScope_FailsWithPinnedNotClosedMessage()
    {
        AddPeriod(PastYear, Month, EvaluationPeriodStatus.Open);

        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter());

        Assert.False(result.Success);
        Assert.Equal(NotClosedMessage, result.Message);
    }


    // =========================================================
    // 12. Closed-period guard: future period
    // =========================================================

    [Fact]
    public async Task Validation_FutureClosedScope_FailsWithPinnedFutureMessage()
    {
        var (year, month) = NextMonthScope();

        AddPeriod(
            year,
            month,
            EvaluationPeriodStatus.Closed);

        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(year, month: month));

        Assert.False(result.Success);
        Assert.Equal(FutureMessage, result.Message);
    }


    // =========================================================
    // 13. Period narrowing: Month supplied with a Quarterly
    //     period -> exact ValidatePeriodFilter string
    // =========================================================

    [Fact]
    public async Task Validation_MonthWithQuarterlyPeriod_FailsWithPinnedValidatePeriodFilterMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(
                    period: EvaluationReportPeriod.Quarterly,
                    month: Month,
                    quarter: 1));

        Assert.False(result.Success);
        Assert.Equal(MonthWithQuarterlyMessage, result.Message);
    }


    // =========================================================
    // 14. Period narrowing: default Monthly shape without a
    //     Month -> exact ValidatePeriodFilter string
    // =========================================================

    [Fact]
    public async Task Validation_MonthlyWithoutMonth_FailsWithPinnedValidatePeriodFilterMessage()
    {
        var result =
            await _queries.ValidateOverviewDetailFilterAsync(
                DetailFilter(month: null));

        Assert.False(result.Success);
        Assert.Equal(MonthlyWithoutMonthMessage, result.Message);
    }
}
