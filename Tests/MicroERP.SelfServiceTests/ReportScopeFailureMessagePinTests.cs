using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Report scope guard - exact failure-message pins
// (design section 15 11.2 "Closed guard" row; the three strings
// are returned by EmployeeEvaluationQueries.ReportScope.cs:50,
// :56 and :65). The literals are pinned as constants here and at
// least one real failing path per message is driven through the
// existing GetAllEmployeesReportPagedAsync query method.
// Runs on the EF InMemory provider with a unique database name per
// test instance: no shared database, no migrations, no schema.
// =========================================================
public sealed class ReportScopeFailureMessagePinTests : IDisposable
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

    public ReportScopeFailureMessagePinTests()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(
                    $"eval-report-scope-pin-{Guid.NewGuid()}")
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


    // =========================================================
    // 1. The three pinned constants are distinct and non-empty
    // =========================================================

    [Fact]
    public void ThreeScopeGuardMessages_AreDistinctNonEmptyStrings()
    {
        Assert.False(string.IsNullOrWhiteSpace(MissingPeriodMessage));
        Assert.False(string.IsNullOrWhiteSpace(NotClosedMessage));
        Assert.False(string.IsNullOrWhiteSpace(FutureMessage));

        Assert.NotEqual(MissingPeriodMessage, NotClosedMessage);
        Assert.NotEqual(MissingPeriodMessage, FutureMessage);
        Assert.NotEqual(NotClosedMessage, FutureMessage);
    }


    // =========================================================
    // 2. One real failing path per pinned message
    // =========================================================

    [Fact]
    public async Task MissingPeriod_Failure_ReturnsPinnedMessage()
    {
        var result =
            await _queries.GetAllEmployeesReportPagedAsync(
                AllEmployeesFilter());

        Assert.False(result.Success);
        Assert.Equal(MissingPeriodMessage, result.Message);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task OpenPeriod_Failure_ReturnsPinnedMessage()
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
    public async Task FutureClosedPeriod_Failure_ReturnsPinnedMessage()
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
        Assert.Null(result.Data);
    }
}
