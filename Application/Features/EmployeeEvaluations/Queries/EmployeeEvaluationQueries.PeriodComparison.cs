using System.Globalization;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

// =========================================================
// Period Comparison (Overview Group 4 - PC contract)
// Current bucket vs the latest eligible earlier closed bucket of
// the SAME period type, grouped per TemplateId (PC-Q1..PC-Q4,
// ambiguities A-E, the 2026-11-21 transport decisions and the
// 2026-11-22 technical/window-eligibility decisions R1-R4 - all
// Approved Decision, see
// EmployeeEvaluationOverview-PeriodComparison-Contract-Proposal.md).
// Binding behaviour implemented here:
//   - current scope via ResolveOverviewScopeAsync (ValidatePeriodFilter
//     sub-selector rules + EnsureReportScopeIsClosedAsync); a failure
//     returns Result<PeriodComparisonDto>.Failure inside HTTP 200.
//     The PREVIOUS side never runs that guard - it is selected by the
//     eligibility walk below, so it can only yield a period or null
//     (PC-Q2), never a guard failure.
//   - population on BOTH sides: Status == Approved (ApplyOverviewApprovedOnly)
//     + IsActive == true (ApplyOverviewEligibleEmployees) + the model-wide
//     IsDeleted == false global filter; NO EmployeeStatus condition (D7/Q4).
//   - previous-period selection (PC-Q3 + decision B + section 4.3):
//     same period type only; immediately preceding bucket first; if it is
//     not closed (or does not exist), continue backward across years to
//     the latest eligible earlier closed bucket; a bucket is eligible only
//     when every one of its rows is Closed, its rows fully cover the
//     bucket window (incomplete periods excluded), no row overlaps the
//     current window (overlapping excluded - defensive) and it ends before
//     the current window starts. No eligible bucket -> previousPeriod =
//     null (success, PC-Q2).
//   - aggregation per TemplateId: per-employee mean FIRST, each employee
//     mean rounded Math.Round(x, 2) (RoundScore), then the equal-weight
//     mean of those already-rounded means rounded again 2 dp
//     (EqualWeightAverageRounded). Templates[] = union of both sides,
//     one entry per TemplateId, TemplateId ascending (R3/E); a missing
//     side -> that nested object null; not shared -> comparison null.
//   - deltas from the DISPLAYED rounded averages: DeltaPoints = current -
//     previous (T3), DeltaPercent = 100 * (current - previous) / previous
//     with both rounded Math.Round(..., 2); previous average 0 ->
//     DeltaPercent null (never divide by zero); previous side absent ->
//     both null. The decimal math can never produce NaN/Infinity.
//   - labels reuse Trend's server-culture BuildTrendPeriodLabel /
//     GetMonthName for the top-level metadata only; StartDate is the
//     bucket window start formatted YYYY-MM-DD.
// Not added to IEmployeeEvaluationQueries (approved section 4.4); the
// controller composes this class manually like Trend.
// =========================================================

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Period Comparison
    // Failures (null filter, validation, closed-scope guard) travel
    // through Result<T>.Failure with the pinned messages; the
    // controller always answers HTTP 200 with the wrapper.
    // =========================================================

    public async Task<Result<PeriodComparisonDto>>
        GetPeriodComparisonAsync(
            PeriodComparisonFilterDto filter,
            CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<PeriodComparisonDto>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // Current Scope Resolution
        // ValidatePeriodFilter (strict sub-selector rules) +
        // closed-scope guard + materialized closed period rows of
        // the CURRENT bucket; failure carries the pinned message.
        // The previous side never goes through this guard.
        // =========================================================

        var resolution =
            await ResolveOverviewScopeAsync(
                new OverviewPeriodScope(
                    filter.Year,
                    filter.Period,
                    filter.Month,
                    filter.Quarter,
                    filter.HalfYear),
                cancellationToken);

        if (!resolution.Success)
        {
            return Result<PeriodComparisonDto>
                .Failure(
                    resolution.Message);
        }

        // =========================================================
        // Current bucket window (calendar-aligned: first day of
        // the month / quarter / half-year / year through its last
        // day) - used for the previous-period eligibility rules
        // (earlier-than + overlap) and for the top-level StartDate.
        // =========================================================

        var currentWindow =
            GetPeriodComparisonWindow(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        // =========================================================
        // Previous Bucket Selection
        // Eligibility walk only (never a guard): closed + complete +
        // non-overlapping + strictly earlier + same type, searching
        // backward across years. null -> PC-Q2 success path.
        // =========================================================

        var previousPeriod =
            await ResolvePreviousComparisonPeriodAsync(
                filter.Period,
                currentWindow,
                cancellationToken);

        var currentPeriodIds =
            resolution.Data!.Periods
                .Select(p =>
                    p.Id)
                .ToList();

        var previousPeriodIds =
            previousPeriod?
                .PeriodIds
                .ToList()
            ?? new List<int>();

        var periodIds =
            currentPeriodIds
                .Concat(previousPeriodIds)
                .Distinct()
                .ToList();

        // =========================================================
        // Row Query (single materialization, no N+1)
        // Approved-only evaluations of BOTH period sets whose
        // employee belongs to the Overview population - mirrors
        // Trend / Overview Summary. NO Template join here: the
        // grouping stays on the stored TemplateId column (E4 trap:
        // a join would silently drop soft-deleted templates).
        // =========================================================

        var eligibleEmployees =
            ApplyOverviewEligibleEmployees(
                _context.Employees.AsNoTracking());

        var rows =
            await ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployees.Any(e =>
                        e.Id == x.EmployeeId))
                .Select(x =>
                    new PeriodComparisonRow(
                        x.PeriodId,
                        x.TemplateId,
                        x.EmployeeId,
                        x.TotalScore))
                .ToListAsync(cancellationToken);

        var currentPeriodIdSet =
            currentPeriodIds.ToHashSet();

        var previousPeriodIdSet =
            previousPeriodIds.ToHashSet();

        var currentRows =
            rows
                .Where(r =>
                    currentPeriodIdSet.Contains(r.PeriodId))
                .ToList();

        var previousRows =
            rows
                .Where(r =>
                    previousPeriodIdSet.Contains(r.PeriodId))
                .ToList();

        var currentSide =
            AggregatePeriodComparisonSide(currentRows);

        var previousSide =
            previousPeriod == null
                ? new Dictionary<int, PeriodComparisonSideValue>()
                : AggregatePeriodComparisonSide(previousRows);

        // =========================================================
        // Template universe = UNION of both sides (R3), ordered by
        // TemplateId ascending (E). A template present on one side
        // only keeps its data and gets comparison = null (PC-Q4).
        // =========================================================

        var templateIds =
            currentRows
                .Select(r =>
                    r.TemplateId)
                .Concat(previousRows
                    .Select(r =>
                        r.TemplateId))
                .Distinct()
                .OrderBy(id =>
                    id)
                .ToList();

        // =========================================================
        // Template metadata - ONE EvaluationTemplates-only lookup;
        // IgnoreQueryFilters is scoped to THIS query alone so a
        // soft-deleted template still resolves for labelling (E4/
        // PV9: original name + TemplateIsDeleted = true) while the
        // EmployeeEvaluations row query above keeps its global
        // IsDeleted == false filter untouched. An unresolvable id
        // yields TemplateName = null and TemplateIsDeleted = false.
        // =========================================================

        var templates =
            await _context.EvaluationTemplates
                .IgnoreQueryFilters()
                .Where(t =>
                    templateIds.Contains(t.Id))
                .Select(t =>
                    new
                    {
                        t.Id,
                        t.Name,
                        t.IsDeleted
                    })
                .ToListAsync(cancellationToken);

        var templateLookup =
            templates.ToDictionary(
                t =>
                    t.Id,
                t =>
                    (Name: (string?)t.Name, t.IsDeleted));

        // =========================================================
        // Per-template entries (one per TemplateId, ascending):
        // side object null when that side has no rows for the
        // template; comparison null when either side is missing.
        // =========================================================

        var entries =
            new List<PeriodComparisonTemplateDto>();

        foreach (var templateId in templateIds)
        {
            string? templateName =
                null;

            var templateIsDeleted =
                false;

            if (templateLookup.TryGetValue(
                    templateId,
                    out var template))
            {
                templateName =
                    template.Name;

                templateIsDeleted =
                    template.IsDeleted;
            }

            PeriodComparisonDeltaDto? comparison =
                null;

            if (currentSide.TryGetValue(
                    templateId,
                    out var currentSideValue) &&
                previousSide.TryGetValue(
                    templateId,
                    out var previousSideValue))
            {
                // Deltas from the DISPLAYED (already rounded)
                // averages, both rounded 2 dp (2026-11-21 rule).
                var deltaPoints =
                    Math.Round(
                        currentSideValue.Average -
                        previousSideValue.Average,
                        2);

                decimal? deltaPercent =
                    previousSideValue.Average == 0m
                        ? null
                        : Math.Round(
                            100m *
                            (currentSideValue.Average -
                             previousSideValue.Average) /
                            previousSideValue.Average,
                            2);

                comparison =
                    new PeriodComparisonDeltaDto
                    {
                        DeltaPoints =
                            deltaPoints,

                        DeltaPercent =
                            deltaPercent
                    };
            }

            PeriodComparisonTemplatePeriodDto? currentEntry =
                null;

            if (currentSide.TryGetValue(
                    templateId,
                    out var currentSideEntry))
            {
                currentEntry =
                    new PeriodComparisonTemplatePeriodDto
                    {
                        Average =
                            currentSideEntry.Average,

                        Count =
                            currentSideEntry.Count
                    };
            }

            PeriodComparisonTemplatePeriodDto? previousEntry =
                null;

            if (previousSide.TryGetValue(
                    templateId,
                    out var previousSideEntry))
            {
                previousEntry =
                    new PeriodComparisonTemplatePeriodDto
                    {
                        Average =
                            previousSideEntry.Average,

                        Count =
                            previousSideEntry.Count
                    };
            }

            entries.Add(
                new PeriodComparisonTemplateDto
                {
                    TemplateId =
                        templateId,

                    TemplateName =
                        templateName,

                    TemplateIsDeleted =
                        templateIsDeleted,

                    CurrentPeriod =
                        currentEntry,

                    PreviousPeriod =
                        previousEntry,

                    Comparison =
                        comparison
                });
        }

        // =========================================================
        // Top-level period metadata (label + startDate only - R2/
        // R4); PreviousPeriod null when no eligible previous
        // bucket exists (PC-Q2 - success, never failure).
        // =========================================================

        var dto =
            new PeriodComparisonDto
            {
                CurrentPeriod =
                    new PeriodComparisonPeriodDto
                    {
                        Label =
                            BuildTrendPeriodLabel(
                                currentWindow.Start.Year,
                                filter.Period,
                                currentWindow.Start.Month),

                        StartDate =
                            FormatPeriodComparisonStartDate(
                                currentWindow.Start)
                    },

                PreviousPeriod =
                    previousPeriod == null
                        ? null
                        : new PeriodComparisonPeriodDto
                        {
                            Label =
                                BuildTrendPeriodLabel(
                                    previousPeriod.WindowStart.Year,
                                    filter.Period,
                                    previousPeriod.WindowStart.Month),

                            StartDate =
                                FormatPeriodComparisonStartDate(
                                    previousPeriod.WindowStart)
                        },

                Templates =
                    entries
            };

        return Result<PeriodComparisonDto>
            .Succeeded(dto);
    }


    // =========================================================
    // Current Bucket Window
    // Calendar-aligned window of the requested bucket:
    // Monthly [month 1 .. month last day], Quarterly
    // [quarter start 1st .. quarter end last day], HalfYearly
    // [1/7 1st .. 6/12 last day], Yearly [Jan 1 .. Dec 31].
    // The sub-selectors are guaranteed present here - the scope
    // resolution above already ran the strict ValidatePeriodFilter
    // sub-selector rules (Monthly requires Month, Quarterly requires
    // Quarter, HalfYearly requires HalfYear, Yearly forbids them).
    // =========================================================

    private static (DateOnly Start, DateOnly End)
        GetPeriodComparisonWindow(
            int year,
            EvaluationReportPeriod period,
            int? month,
            int? quarter,
            int? halfYear)
    {
        var startMonth =
            period switch
            {
                EvaluationReportPeriod.Monthly =>
                    month ?? 1,

                EvaluationReportPeriod.Quarterly =>
                    quarter.HasValue
                        ? ((quarter.Value - 1) * 3) + 1
                        : 1,

                EvaluationReportPeriod.HalfYearly =>
                    halfYear == 2 ? 7 : 1,

                _ =>
                    1
            };

        return (
            new DateOnly(year, startMonth, 1),
            GetPeriodComparisonWindowEnd(
                period,
                new DateOnly(year, startMonth, 1)));
    }


    private static int GetPeriodComparisonEndMonth(
        EvaluationReportPeriod period,
        int startMonth)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                startMonth,

            EvaluationReportPeriod.Quarterly =>
                startMonth + 2,

            EvaluationReportPeriod.HalfYearly =>
                startMonth + 5,

            _ =>
                12
        };
    }


    // =========================================================
    // Bucket window end: last day of the month / quarter /
    // half-year / year that starts at windowStart.
    // =========================================================

    private static DateOnly GetPeriodComparisonWindowEnd(
        EvaluationReportPeriod period,
        DateOnly windowStart)
    {
        var endMonth =
            GetPeriodComparisonEndMonth(
                period,
                windowStart.Month);

        return new DateOnly(
            windowStart.Year,
            endMonth,
            DateTime.DaysInMonth(
                windowStart.Year,
                endMonth));
    }


    // =========================================================
    // Previous Bucket Window Start
    // Bucket of a period row under the REQUESTED type, reusing
    // Trend's bucket snapping (Monthly keeps the month,
    // Quarterly snaps to 1/4/7/10, HalfYearly to 1/7, Yearly to
    // 1). Buckets never cross calendar years, so the row's year
    // is the bucket year.
    // =========================================================

    private static DateOnly GetPeriodComparisonBucketStart(
        EvaluationReportPeriod period,
        DateOnly startDate)
    {
        var bucketMonth =
            GetTrendBucketMonth(
                period,
                startDate.Month);

        return new DateOnly(
            startDate.Year,
            bucketMonth,
            1);
    }


    // =========================================================
    // Previous Bucket Selection (PC-Q3 + decision B + section 4.3)
    // One materialized query over every period row strictly before
    // the current window start (global IsDeleted == false applies),
    // grouped into same-type buckets, evaluated latest-first:
    //   1. bucket ends before the current window starts
    //      (previous earlier than current - defensive);
    //   2. every row of the bucket is Closed (both periods closed);
    //   3. no row overlaps the current window (overlapping periods
    //      excluded - defensive, Option A);
    //   4. the rows fully cover the bucket window (incomplete
    //      periods excluded).
    // First eligible bucket wins (latest eligible = the immediately
    // preceding period when it qualifies, otherwise the latest
    // earlier one); none -> null (PC-Q2 success path). The search
    // is never restricted to the same calendar year.
    // =========================================================

    private async Task<PeriodComparisonPreviousPeriod?>
        ResolvePreviousComparisonPeriodAsync(
            EvaluationReportPeriod period,
            (DateOnly Start, DateOnly End) currentWindow,
            CancellationToken ct)
    {
        var candidateRows =
            await _context.EvaluationPeriods
                .AsNoTracking()
                .Where(p =>
                    p.StartDate < currentWindow.Start)
                .Select(p =>
                    new PeriodComparisonPeriodRow(
                        p.Id,
                        p.StartDate,
                        p.EndDate,
                        p.Status))
                .ToListAsync(ct);

        if (candidateRows.Count == 0)
        {
            return null;
        }

        var buckets =
            candidateRows
                .GroupBy(p =>
                    GetPeriodComparisonBucketStart(
                        period,
                        p.StartDate))
                .Select(g =>
                    new
                    {
                        WindowStart =
                            g.Key,

                        Rows =
                            g.ToList()
                    })
                .OrderByDescending(b =>
                    b.WindowStart)
                .ToList();

        foreach (var bucket in buckets)
        {
            var windowEnd =
                GetPeriodComparisonWindowEnd(
                    period,
                    bucket.WindowStart);

            // Previous must be strictly earlier than current.
            if (windowEnd >= currentWindow.Start)
            {
                continue;
            }

            // Both periods must be closed (current is already
            // guaranteed by the scope guard above).
            if (bucket.Rows.Any(r =>
                    r.Status !=
                    EvaluationPeriodStatus.Closed))
            {
                continue;
            }

            // Overlapping periods excluded (defensive).
            if (bucket.Rows.Any(r =>
                    r.StartDate <= currentWindow.End &&
                    r.EndDate >= currentWindow.Start))
            {
                continue;
            }

            // Incomplete periods excluded: the rows must fully
            // cover the bucket window (missing months of a
            // multi-month bucket and truncated single-month rows
            // both fail here).
            if (!IsPeriodComparisonWindowCovered(
                    bucket.WindowStart,
                    windowEnd,
                    bucket.Rows))
            {
                continue;
            }

            return new PeriodComparisonPreviousPeriod(
                bucket.WindowStart,
                bucket.Rows
                    .Select(r =>
                        r.Id)
                    .ToList());
        }

        return null;
    }


    // =========================================================
    // Window Coverage (incomplete-period rule)
    // Walking the rows in StartDate order, every day of
    // [windowStart, windowEnd] must be covered by the union of
    // the row ranges: the first row must start on the window
    // start, no row may start after a gap, and the last row must
    // reach the window end.
    // =========================================================

    private static bool IsPeriodComparisonWindowCovered(
        DateOnly windowStart,
        DateOnly windowEnd,
        IEnumerable<PeriodComparisonPeriodRow> rows)
    {
        var cursor =
            windowStart;

        foreach (var row in rows.OrderBy(r =>
                     r.StartDate))
        {
            if (row.StartDate > cursor)
            {
                return false;
            }

            if (row.EndDate >= cursor)
            {
                cursor =
                    row.EndDate.AddDays(1);
            }
        }

        return cursor > windowEnd;
    }


    // =========================================================
    // Per-Side Template Aggregation (Q5 equal weight)
    // Per-employee within-side mean FIRST (RoundScore, 2 dp), then
    // the equal-weight mean of those already-rounded employee
    // means (EqualWeightAverageRounded, 2 dp). Count = approved
    // evaluation rows of the template on this side (C). Never
    // blends templates; an empty side simply yields no entry.
    // =========================================================

    private static Dictionary<int, PeriodComparisonSideValue>
        AggregatePeriodComparisonSide(
            IEnumerable<PeriodComparisonRow> rows)
    {
        var sides =
            new Dictionary<int, PeriodComparisonSideValue>();

        foreach (var group in rows.GroupBy(r => r.TemplateId))
        {
            var employeeAverages =
                group
                    .GroupBy(r =>
                        r.EmployeeId)
                    .Select(employee =>
                        RoundScore(
                            employee.Average(r =>
                                r.TotalScore)));

            var average =
                EqualWeightAverageRounded(employeeAverages);

            if (average == null)
            {
                // Unreachable: a group only exists with >= 1 row,
                // so EqualWeightAverageRounded never sees an
                // empty sequence here.
                continue;
            }

            sides[group.Key] =
                new PeriodComparisonSideValue(
                    average.Value,
                    group.Count());
        }

        return sides;
    }


    // =========================================================
    // StartDate formatting - period start date as YYYY-MM-DD.
    // =========================================================

    private static string FormatPeriodComparisonStartDate(
        DateOnly startDate)
    {
        return startDate.ToString(
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);
    }


    // =========================================================
    // Private Contract Types (this file only - never shared)
    // =========================================================

    private sealed record PeriodComparisonRow(
        int PeriodId,
        int TemplateId,
        int EmployeeId,
        decimal TotalScore);

    private sealed record PeriodComparisonSideValue(
        decimal Average,
        int Count);

    private sealed record PeriodComparisonPreviousPeriod(
        DateOnly WindowStart,
        List<int> PeriodIds);

    private sealed record PeriodComparisonPeriodRow(
        int Id,
        DateOnly StartDate,
        DateOnly EndDate,
        EvaluationPeriodStatus Status);
}
