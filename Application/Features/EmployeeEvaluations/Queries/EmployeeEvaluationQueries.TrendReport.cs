using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

// =========================================================
// Performance Trends (Overview Group 4 - Phase B)
// One flat List<TrendPointDto> over the closed periods of the
// requested year: one point per (bucket, TemplateId) cell in the
// P5 grid (all in-scope buckets x every template series present
// in scope), ordered bucket ascending (Year, then Month) then
// TemplateId ASC. A cell with zero Approved evaluations is
// still included with null metrics (P5 Option A). The client
// groups by TemplateId into one series per template (D6/Q6.4) -
// the server never merges templates.
// Binding decisions:
//   - RELAXED validation is T-specific per design §8 §2.4: the
//     Trend read path must produce a full bucket sequence even
//     when the narrowing sub-selectors (Month/Quarter/HalfYear)
//     are absent, so the three "required sub-selector" rules of
//     ValidatePeriodFilter are NOT applied here. Every other
//     rule (year range, month 1-12, quarter 1-4, half-year 1-2,
//     enum validity incl. undefined values such as a Daily-style
//     cast, and the cross-selector restrictions) is kept with
//     byte-identical failure messages. No shared file and no
//     existing endpoint/validation is edited for this.
//   - The closed-periods-only guard (D2) is still enforced
//     directly through EnsureReportScopeIsClosedAsync BEFORE any
//     row query - pinned failure messages unchanged; a missing/
//     open/future scope fails, it is never reported as empty
//     data.
//   - Approved-only rows (D1/Q3) via ApplyOverviewApprovedOnly;
//     Overview population IsActive == true with NO EmployeeStatus
//     condition (D7/Q4) via ApplyOverviewEligibleEmployees plus
//     the model-wide IsDeleted == false filter.
//   - Equal-weight cell math (Q5): per-employee within-cell mean
//     first, then the mean of those means (RoundScore /
//     EqualWeightAverageRounded, Math.Round 2 dp - R6);
//     EvaluatedCount = count of Approved ROWS in the cell.
//   - Template labels come from ONE separate EvaluationTemplates
//     query with IgnoreQueryFilters scoped to THAT query only -
//     never wrapped around EmployeeEvaluations - so scores stay
//     grouped on the stored TemplateId column while a soft-
//     deleted template still resolves for labelling (E4/PV9:
//     label = name + " (Deleted)", TemplateIsDeleted = true; an
//     unresolvable id yields TemplateName = null and
//     TemplateIsDeleted = false).
//   - Cell FinalRate = CalculateFinalRate(AverageScore) for
//     every evaluated point - derived, never row-averaged. For
//     a zero-data cell both AverageScore and FinalRate are null
//     (P5 Option A - never fabricated 0).
// P5 RESOLVED (Option A, approved 2026-11-19): cells with zero
// evaluations are INCLUDED with null metrics (AverageScore =
// null, FinalRate = null, EvaluatedCount = 0); a cell with rows
// keeps its computed metrics (a real computed 0 stays 0). The
// grid = in-scope buckets x templates present in scope (distinct
// TemplateIds with >= 1 qualifying row). An empty scope (no rows
// at all) is still Success with an empty list - the T universe
// is the evaluation rows, unlike Department Summary whose
// universe is the Departments table (design §8 §2.5 / §3.6).
// =========================================================

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Trend Report
    // Failures (null filter, relaxed validation, missing
    // department, closed-scope guard) travel through
    // Result<T>.Failure with the pinned messages; the controller
    // always answers HTTP 200 with the wrapper in the body.
    // =========================================================

    public async Task<Result<List<TrendPointDto>>>
        GetTrendAsync(
            TrendReportFilterDto filter,
            CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<List<TrendPointDto>>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // T-specific relaxed period validation (design §8 §2.4)
        // =========================================================

        var validation =
            ValidateTrendPeriodFilter(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        if (!validation.Success)
        {
            return Result<List<TrendPointDto>>
                .Failure(
                    validation.Message);
        }

        // =========================================================
        // Department existence (optional narrowing selector)
        // =========================================================

        if (filter.DepartmentId.HasValue)
        {
            var departmentExists =
                await _context.Departments
                    .AsNoTracking()
                    .AnyAsync(
                        x => x.Id == filter.DepartmentId.Value,
                        cancellationToken);

            if (!departmentExists)
            {
                return Result<List<TrendPointDto>>
                    .Failure(
                        "Department not found.");
            }
        }

        // =========================================================
        // Closed-periods-only guard (D2)
        // Called directly - deliberately NOT through
        // ResolveOverviewScopeAsync, which would re-run the
        // strict sub-selector rules this read path relaxes.
        // =========================================================

        var scopeError =
            await EnsureReportScopeIsClosedAsync(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear,
                cancellationToken);

        if (scopeError != null)
        {
            return Result<List<TrendPointDto>>
                .Failure(scopeError);
        }

        // =========================================================
        // Materialize the closed period rows of the scope
        // (mirrors OverviewCommon.ResolveOverviewScopeAsync: same
        // month set from GetMonthsInScope + same year predicate +
        // OrderBy StartDate), then map every period row to its
        // bucket start month (design §8 §2.2).
        // =========================================================

        var months =
            GetMonthsInScope(
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        var periods =
            await _context.EvaluationPeriods
                .Where(p =>
                    months.Contains(p.StartDate.Month))
                .Where(p =>
                    p.StartDate.Year == filter.Year)
                .OrderBy(p =>
                    p.StartDate)
                .Select(p =>
                    new
                    {
                        p.Id,
                        p.StartDate
                    })
                .ToListAsync(cancellationToken);

        var periodIds =
            periods
                .Select(p =>
                    p.Id)
                .ToList();

        var bucketMonthByPeriodId =
            periods.ToDictionary(
                p =>
                    p.Id,
                p =>
                    GetTrendBucketMonth(
                        filter.Period,
                        p.StartDate.Month));

        if (periodIds.Count == 0)
        {
            return Result<List<TrendPointDto>>
                .Succeeded(
                    new List<TrendPointDto>());
        }

        // =========================================================
        // Single materialized row query (no N+1, dominant repo
        // pattern): Approved-only evaluations inside the closed
        // period set whose employee belongs to the Overview
        // population, optionally narrowed to one department.
        // Aggregation runs in memory afterwards - never inside
        // the EF expression tree.
        // =========================================================

        var eligibleEmployees =
            ApplyOverviewEligibleEmployees(
                _context.Employees.AsNoTracking());

        if (filter.DepartmentId.HasValue)
        {
            var departmentId =
                filter.DepartmentId.Value;

            eligibleEmployees =
                eligibleEmployees
                    .Where(e =>
                        e.DepartmentId == departmentId);
        }

        var rows =
            await ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployees.Any(e =>
                        e.Id == x.EmployeeId))
                .Select(x =>
                    new
                    {
                        x.PeriodId,
                        x.TemplateId,
                        x.EmployeeId,
                        x.TotalScore
                    })
                .ToListAsync(cancellationToken);

        // =========================================================
        // Empty scope: no qualifying rows at all -> Success with
        // an empty list (design §8 §2.5 - kept; the P5 grid has
        // no universe to expand without rows).
        // =========================================================

        if (rows.Count == 0)
        {
            return Result<List<TrendPointDto>>
                .Succeeded(
                    new List<TrendPointDto>());
        }

        // =========================================================
        // P5 grid universes (design §3.6 / §16 - Option A):
        //   - bucket months = every in-scope period bucket,
        //     derived from the period rows materialized above;
        //   - template series = distinct TemplateIds with >= 1
        //     qualifying row in scope (a template with no rows
        //     anywhere in scope introduces no series).
        // =========================================================

        var bucketMonths =
            bucketMonthByPeriodId.Values
                .Distinct()
                .OrderBy(m =>
                    m)
                .ToList();

        var templateIds =
            rows
                .Select(r =>
                    r.TemplateId)
                .Distinct()
                .OrderBy(id =>
                    id)
                .ToList();

        // =========================================================
        // Cell lookup: keyed by (bucket start month, TemplateId).
        // P5: a bucket/template combination with zero rows simply
        // misses here - it is filled with null metrics below,
        // never omitted.
        // =========================================================

        var cellData =
            rows
                .GroupBy(r =>
                    new
                    {
                        BucketMonth =
                            bucketMonthByPeriodId[r.PeriodId],
                        r.TemplateId
                    })
                .ToDictionary(
                    g =>
                        (g.Key.BucketMonth, g.Key.TemplateId),
                    g =>
                        g.ToList());

        // =========================================================
        // Template labels - ONE EvaluationTemplates-only query;
        // IgnoreQueryFilters is scoped to THIS query alone so a
        // soft-deleted template resolves for labelling (E4/PV9)
        // while the EmployeeEvaluations row query above keeps its
        // global IsDeleted == false filter untouched.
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
                    (t.Name, t.IsDeleted));

        // =========================================================
        // Points: full P5 grid = bucketMonths x templateIds.
        // Evaluated cell: per-employee within-cell mean FIRST,
        // then the equal-weight mean of those means (Q5);
        // EvaluatedCount = Approved ROWS in the cell (coordinator
        // decision - the Q5 count metric, NOT distinct employees);
        // FinalRate derived from the cell AverageScore.
        // Zero-data cell (P5 Option A): EvaluatedCount = 0,
        // AverageScore = null, FinalRate = null - never
        // fabricated 0, never omitted.
        // =========================================================

        var points =
            new List<TrendPointDto>();

        foreach (var bucketMonth in bucketMonths)
        {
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
                    templateIsDeleted =
                        template.IsDeleted;

                    templateName =
                        template.IsDeleted
                            ? template.Name + " (Deleted)"
                            : template.Name;
                }

                if (!cellData.TryGetValue(
                        (bucketMonth, templateId),
                        out var cellRows))
                {
                    // P5 zero-data cell: include the point with
                    // null metrics (never fabricated 0).
                    points.Add(
                        new TrendPointDto
                        {
                            Year =
                                filter.Year,

                            Month =
                                bucketMonth,

                            PeriodLabel =
                                BuildTrendPeriodLabel(
                                    filter.Year,
                                    filter.Period,
                                    bucketMonth),

                            TemplateId =
                                templateId,

                            TemplateName =
                                templateName,

                            TemplateIsDeleted =
                                templateIsDeleted,

                            AverageScore =
                                null,

                            EvaluatedCount =
                                0,

                            FinalRate =
                                null
                        });

                    continue;
                }

                var employeeMeans =
                    cellRows
                        .GroupBy(r =>
                            r.EmployeeId)
                        .Select(employee =>
                            RoundScore(
                                employee.Average(r =>
                                    r.TotalScore)));

                var averageScore =
                    EqualWeightAverageRounded(
                        employeeMeans);

                if (averageScore == null)
                {
                    // Unreachable: a cell only exists in
                    // cellData when it holds >= 1 row, so
                    // EqualWeightAverageRounded can never see an
                    // empty sequence here.
                    continue;
                }

                points.Add(
                    new TrendPointDto
                    {
                        Year =
                            filter.Year,

                        Month =
                            bucketMonth,

                        PeriodLabel =
                            BuildTrendPeriodLabel(
                                filter.Year,
                                filter.Period,
                                bucketMonth),

                        TemplateId =
                            templateId,

                        TemplateName =
                            templateName,

                        TemplateIsDeleted =
                            templateIsDeleted,

                        AverageScore =
                            averageScore.Value,

                        EvaluatedCount =
                            cellRows.Count,

                        FinalRate =
                            _evaluationCalculationService
                                .CalculateFinalRate(
                                    averageScore.Value)
                    });
            }
        }

        // =========================================================
        // Ordering: bucket ascending (Year, then Month), then
        // TemplateId ASC.
        // =========================================================

        var ordered =
            points
                .OrderBy(p =>
                    p.Year)
                .ThenBy(p =>
                    p.Month)
                .ThenBy(p =>
                    p.TemplateId)
                .ToList();

        return Result<List<TrendPointDto>>
            .Succeeded(ordered);
    }


    // =========================================================
    // Bucket Start Month
    // Derived from EvaluationPeriod.StartDate (design §8 §2.2):
    // Monthly keeps the month; Quarterly snaps to the quarter
    // start months 1/4/7/10; HalfYearly snaps to 1/7; Yearly is
    // a single bucket at month 1. Group key = (Year, this month).
    // =========================================================

    private static int GetTrendBucketMonth(
        EvaluationReportPeriod period,
        int startMonth)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                startMonth,

            EvaluationReportPeriod.Quarterly =>
                ((startMonth - 1) / 3) * 3 + 1,

            EvaluationReportPeriod.HalfYearly =>
                startMonth <= 6 ? 1 : 7,

            EvaluationReportPeriod.Yearly =>
                1,

            _ =>
                startMonth
        };
    }


    // =========================================================
    // Bucket Label
    // Same label patterns as BuildGroupedPeriodLabel (month name
    // + year, Q# + year, H1/H2 + year, year) but computed for
    // the bucket start month instead of a row group.
    // =========================================================

    private static string BuildTrendPeriodLabel(
        int year,
        EvaluationReportPeriod period,
        int bucketMonth)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                $"{GetMonthName(bucketMonth)} {year}",

            EvaluationReportPeriod.Quarterly =>
                $"Q{GetQuarter(bucketMonth)} {year}",

            EvaluationReportPeriod.HalfYearly =>
                bucketMonth <= 6
                    ? $"H1 {year}"
                    : $"H2 {year}",

            EvaluationReportPeriod.Yearly =>
                year.ToString(),

            _ =>
                year.ToString()
        };
    }


    // =========================================================
    // T-specific Relaxed Period Validation (design §8 §2.4)
    // Byte-identical rules and failure messages to
    // ValidatePeriodFilter (EmployeeEvaluationQueries.cs) EXCEPT
    // the three "required sub-selector" rules this read path
    // deliberately drops so the full bucket sequence is produced
    // when Month/Quarter/HalfYear are absent:
    //   - "Month is required for monthly reports."
    //   - "Quarter is required for quarterly reports."
    //   - "Half-year is required for half-yearly reports."
    // Everything else - year range, Month 1-12, Quarter 1-4,
    // HalfYear 1-2, enum validity (undefined values such as a
    // Daily/Weekly-style cast are rejected), quarter/half-year
    // period compatibility, and the "must be empty" restrictions
    // of each granularity - is kept unchanged. Shared helpers
    // are NOT edited; this replica lives in this file only.
    // =========================================================

    private static Result<bool>
        ValidateTrendPeriodFilter(
            int year,
            EvaluationReportPeriod period,
            int? month,
            int? quarter,
            int? halfYear)
    {
        // =========================================================
        // Year
        // =========================================================

        if (year <= 0)
        {
            return Result<bool>.Failure(
                "Year must be greater than zero.");
        }


        // =========================================================
        // Period
        // =========================================================

        if (!Enum.IsDefined(
            typeof(EvaluationReportPeriod),
            period))
        {
            return Result<bool>.Failure(
                "Invalid evaluation report period.");
        }


        // =========================================================
        // Month
        // =========================================================

        if (month.HasValue &&
            (month.Value < 1 ||
             month.Value > 12))
        {
            return Result<bool>.Failure(
                "Month must be between 1 and 12.");
        }


        // =========================================================
        // Quarter
        // =========================================================

        if (quarter.HasValue &&
            (quarter.Value < 1 ||
             quarter.Value > 4))
        {
            return Result<bool>.Failure(
                "Quarter must be between 1 and 4.");
        }

        // =========================================================
        // Quarter requires Quarterly Period
        // =========================================================

        if (quarter.HasValue &&
            period != EvaluationReportPeriod.Quarterly)
        {
            return Result<bool>.Failure(
                "Quarter can only be used with quarterly reports.");
        }

        // =========================================================
        // Half Year
        // =========================================================

        if (halfYear.HasValue &&
            (halfYear.Value < 1 ||
             halfYear.Value > 2))
        {
            return Result<bool>.Failure(
                "Half-year must be either 1 or 2.");
        }

        if (halfYear.HasValue &&
            period != EvaluationReportPeriod.HalfYearly)
        {
            return Result<bool>.Failure(
                "Half-year can only be used with half-yearly reports.");
        }

        // =========================================================
        // Monthly
        // ("Month is required for monthly reports." is the
        //  dropped T-specific rule - Trend accepts a full-year
        //  Monthly bucket sequence without a Month)
        // =========================================================

        if (period == EvaluationReportPeriod.Monthly)
        {
            if (quarter.HasValue)
            {
                return Result<bool>.Failure(
                    "Quarter must be empty for monthly reports.");
            }
        }


        // =========================================================
        // Quarterly
        // ("Quarter is required for quarterly reports." is the
        //  dropped T-specific rule)
        // =========================================================

        if (period == EvaluationReportPeriod.Quarterly)
        {
            if (month.HasValue)
            {
                return Result<bool>.Failure(
                    "Month must be empty for quarterly reports.");
            }
        }


        // =========================================================
        // Half Yearly
        // ("Half-year is required for half-yearly reports." is
        //  the dropped T-specific rule)
        // =========================================================

        if (period == EvaluationReportPeriod.HalfYearly)
        {
            if (month.HasValue)
            {
                return Result<bool>.Failure(
                    "Month cannot be used with half-yearly reports.");
            }

            if (quarter.HasValue)
            {
                return Result<bool>.Failure(
                    "Quarter cannot be used with half-yearly reports.");
            }
        }


        // =========================================================
        // Yearly
        // =========================================================

        if (period == EvaluationReportPeriod.Yearly)
        {
            if (month.HasValue)
            {
                return Result<bool>.Failure(
                    "Month cannot be used with yearly reports.");
            }

            if (quarter.HasValue)
            {
                return Result<bool>.Failure(
                    "Quarter cannot be used with yearly reports.");
            }

            if (halfYear.HasValue)
            {
                return Result<bool>.Failure(
                    "Half-year cannot be used with yearly reports.");
            }
        }


        return Result<bool>.Succeeded(true);
    }
}
