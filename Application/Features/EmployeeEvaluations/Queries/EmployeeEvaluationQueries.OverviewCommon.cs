using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.EmployeeEvaluations;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

// =========================================================
// Overview Common Query Layer (P1)
// Shared scope resolution, population/status filters and the
// Q6.3 + PV6 evaluation-coverage aggregation consumed by every
// Overview endpoint. Binding decisions: Approved-only (D1/Q3),
// closed-scope guard reuse (D2), no From-To dates (D5),
// population IsActive == true with no EmployeeStatus (D7/Q4),
// Math.Round(x, 2) rounding (R6), null-not-0 for empty
// numerics (Q6.5).
// =========================================================

// =========================================================
// Overview Contract Types
// =========================================================

public sealed record OverviewPeriodScope(
    int Year,
    EvaluationReportPeriod Period,
    int? Month,
    int? Quarter,
    int? HalfYear);

public sealed record OverviewClosedPeriod(
    int Id,
    DateOnly StartDate);

public sealed record OverviewScopeResolution(
    OverviewPeriodScope Scope,
    IReadOnlyList<OverviewClosedPeriod> Periods);

// CompletionRate is null when Opportunities == 0 (Q6.5) and
// otherwise Math.Round(100m * CoveredOpportunities /
// Opportunities, 2); a truthful 0 is produced when
// Opportunities > 0 and CoveredOpportunities == 0.
public sealed record OverviewCoverageAggregate(
    int EligibleEmployees,
    int ClosedPeriodsInScope,
    int Opportunities,
    int CoveredOpportunities,
    decimal? CompletionRate,
    int UniqueEmployeesEvaluated);

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Scope Resolution
    // ValidatePeriodFilter + the existing closed-scope guard,
    // then materialize the closed period rows of the SAME scope
    // (the guard only returns a message, not the rows).
    // =========================================================

    private async Task<Result<OverviewScopeResolution>>
        ResolveOverviewScopeAsync(
            OverviewPeriodScope scope,
            CancellationToken ct)
    {
        var validation =
            ValidatePeriodFilter(
                scope.Year,
                scope.Period,
                scope.Month,
                scope.Quarter,
                scope.HalfYear);

        if (!validation.Success)
        {
            return Result<OverviewScopeResolution>
                .Failure(
                    validation.Message);
        }

        var scopeError =
            await EnsureReportScopeIsClosedAsync(
                scope.Year,
                scope.Period,
                scope.Month,
                scope.Quarter,
                scope.HalfYear,
                ct);

        if (scopeError != null)
        {
            return Result<OverviewScopeResolution>
                .Failure(scopeError);
        }

        // After the passing guard every period returned here is
        // Closed and has not started in the future (D2); this
        // read only materializes Id + StartDate because the
        // guard itself returns a message string, not the rows.
        // The global IsDeleted == false filter on EvaluationPeriod
        // applies implicitly.
        var months =
            GetMonthsInScope(
                scope.Period,
                scope.Month,
                scope.Quarter,
                scope.HalfYear);

        var periods =
            await _context.EvaluationPeriods
                .Where(p =>
                    months.Contains(p.StartDate.Month))
                .Where(p =>
                    p.StartDate.Year == scope.Year)
                .OrderBy(p =>
                    p.StartDate)
                .Select(p =>
                    new OverviewClosedPeriod(
                        p.Id,
                        p.StartDate))
                .ToListAsync(ct);

        return Result<OverviewScopeResolution>
            .Succeeded(
                new OverviewScopeResolution(
                    scope,
                    periods));
    }


    // =========================================================
    // Base Query
    // Composition only - BuildBaseQuery and ApplyYearFilter are
    // untouched; BuildBaseQuery is an instance method, so this
    // helper is an instance method too.
    // =========================================================

    private IQueryable<EmployeeEvaluationQueryModel>
        BuildOverviewBaseQuery(
            OverviewPeriodScope scope)
    {
        return
            ApplyYearFilter(
                BuildBaseQuery(),
                scope.Year);
    }


    // =========================================================
    // Report Period Rows Filter
    // Delegates to the existing FilterByReportPeriod; callers
    // must materialize the query first (ToListAsync), matching
    // the existing report pattern where the period filter runs
    // over an in-memory list, not an IQueryable.
    // =========================================================

    private static List<EmployeeEvaluationQueryModel>
        ApplyOverviewPeriodRowsFilter(
            List<EmployeeEvaluationQueryModel> rows,
            OverviewPeriodScope scope)
    {
        return
            FilterByReportPeriod(
                rows,
                scope.Period,
                scope.Month,
                scope.Quarter,
                scope.HalfYear);
    }


    // =========================================================
    // Approved-Only Filters (D1/Q3)
    // Explicit Status == Approved - NEVER ApplyStatusFilter,
    // whose no-selection default is Submitted || Approved.
    // =========================================================

    private static IQueryable<EmployeeEvaluationQueryModel>
        ApplyOverviewApprovedOnly(
            IQueryable<EmployeeEvaluationQueryModel> query)
    {
        return query.Where(x =>
            x.Status ==
            EmployeeEvaluationStatus.Approved);
    }

    private static IQueryable<EmployeeEvaluation>
        ApplyOverviewApprovedOnly(
            IQueryable<EmployeeEvaluation> query)
    {
        return query.Where(x =>
            x.Status ==
            EmployeeEvaluationStatus.Approved);
    }


    // =========================================================
    // Overview Target Population (D7/Q4)
    // IsActive == true; the global IsDeleted == false filter is
    // applied by EF automatically. No EmployeeStatus condition
    // of any kind (an OnLeave/Suspended employee with IsActive
    // true is part of the population).
    // =========================================================

    private static IQueryable<Employee>
        ApplyOverviewEligibleEmployees(
            IQueryable<Employee> query)
    {
        return query.Where(e =>
            e.IsActive);
    }


    // =========================================================
    // Evaluation Coverage (shared Q6.3 + PV6 aggregation)
    // Opportunities = sum over the selected closed periods of
    // eligible employees whose HireDate is strictly before that
    // period's StartDate (PV6: hired on/after the start date is
    // excluded from that period's opportunities).
    // CoveredOpportunities = Approved evaluations in the closed
    // period set whose EmployeeId is explicitly inside the
    // eligible population (design 4.2, query requirement 4).
    // UniqueEmployeesEvaluated = distinct employees over that
    // same filtered set - a separate indicator, never folded
    // into CompletionRate.
    // =========================================================

    private async Task<OverviewCoverageAggregate>
        ComputeOverviewCoverageAsync(
            IReadOnlyList<OverviewClosedPeriod> closedPeriods,
            CancellationToken ct)
    {
        var eligibleEmployees =
            await ApplyOverviewEligibleEmployees(
                    _context.Employees.AsNoTracking())
                .CountAsync(ct);

        // PV6 hire proration: HireDate is DateTime while
        // StartDate is DateOnly, so "strictly before the period
        // start date" is evaluated against the calendar-day
        // midnight boundary (HireDate < StartDate 00:00 keeps a
        // same-day hire out of that period). The eligible
        // HireDates are materialized once as a single projected
        // column (one round trip) instead of running one
        // CountAsync per period or client-evaluating the whole
        // employees table; the boundary comparison itself runs
        // over that projection only.
        var eligibleHireDates =
            await ApplyOverviewEligibleEmployees(
                    _context.Employees.AsNoTracking())
                .Select(e =>
                    e.HireDate)
                .ToListAsync(ct);

        var closedPeriodsInScope =
            closedPeriods.Count;

        var opportunities = 0;

        foreach (var closedPeriod in closedPeriods)
        {
            var periodStart =
                closedPeriod.StartDate.ToDateTime(
                    TimeOnly.MinValue);

            opportunities +=
                eligibleHireDates.Count(hireDate =>
                    hireDate < periodStart);
        }

        var periodIds =
            closedPeriods
                .Select(p =>
                    p.Id)
                .ToList();

        var eligibleEmployeesQuery =
            ApplyOverviewEligibleEmployees(
                _context.Employees.AsNoTracking());

        var coveredQuery =
            ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployeesQuery.Any(e =>
                        e.Id == x.EmployeeId));

        var coveredOpportunities =
            await coveredQuery
                .CountAsync(ct);

        var uniqueEmployeesEvaluated =
            await coveredQuery
                .Select(x =>
                    x.EmployeeId)
                .Distinct()
                .CountAsync(ct);

        // Q6.5: null (never a numeric 0) when there is no
        // opportunity at all; a truthful 0.00 is returned when
        // opportunities exist but none are covered.
        decimal? completionRate =
            opportunities == 0
                ? null
                : Math.Round(
                    100m * coveredOpportunities / opportunities,
                    2);

        return new OverviewCoverageAggregate(
            eligibleEmployees,
            closedPeriodsInScope,
            opportunities,
            coveredOpportunities,
            completionRate,
            uniqueEmployeesEvaluated);
    }


    // =========================================================
    // Equal-Weight Averaging (Q5) & Rounding (R6)
    // =========================================================

    private static decimal RoundScore(
        decimal value)
    {
        return Math.Round(value, 2);
    }

    private static decimal? EqualWeightAverageRounded(
        IEnumerable<decimal>? employeeAverages)
    {
        // Q6.5: null/empty input yields null (never a numeric
        // 0) and never throws on an empty sequence.
        if (employeeAverages == null)
        {
            return null;
        }

        var averages =
            employeeAverages.ToList();

        if (averages.Count == 0)
        {
            return null;
        }

        return Math.Round(
            averages.Average(),
            2);
    }
}
