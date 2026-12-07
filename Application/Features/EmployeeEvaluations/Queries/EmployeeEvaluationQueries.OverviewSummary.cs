using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

// =========================================================
// Summary KPIs (Overview Group 1 - design §5)
// KPI-1 per-template equal-weight AverageScore (Q5/P13),
// KPI-2 TotalEvaluations (row count), KPI-3 EvaluatedEmployees
// (distinct EmployeeId). KPI-4 Coverage Rate is OMITTED from
// Summary (approved decision); HighestScore/LowestScore are
// indicative-only and excluded.
// Binding decisions reused from the Overview P1 helpers:
//   - null filter / period validation / closed-scope guard via
//     ResolveOverviewScopeAsync (D2 - identical pinned failure
//     strings as Coverage);
//   - Approved-only hard filter (D1/Q3) via
//     ApplyOverviewApprovedOnly - NEVER ApplyStatusFilter;
//   - population IsActive == true with NO EmployeeStatus
//     condition (D7/Q4) via ApplyOverviewEligibleEmployees plus
//     the model-wide IsDeleted == false global filter;
//   - no From-To dates (D5), no paging (§8.2 sketch);
//   - Math.Round(x, 2) banker's rounding (R6) through RoundScore /
//     EqualWeightAverageRounded;
//   - empty scope -> Success with EMPTY TemplateAverages (never a
//     0-valued average) and true counts 0 (Q6.5 semantics).
// E4 trap: the row query NEVER joins x.Template.Name - the
// soft-delete query filter on EvaluationTemplate would silently
// drop evaluation rows of a deleted template. Template labels
// come from ONE separate EvaluationTemplates lookup with
// IgnoreQueryFilters scoped to THAT query only (PV9: display the
// original name of a soft-deleted template); an unresolvable id
// yields TemplateName = null.
// =========================================================

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Summary KPIs
    // Failures (null filter, scope guard, unknown TemplateId /
    // DepartmentId) travel through Result<T>.Failure with the
    // pinned messages before any row query runs.
    // =========================================================

    public async Task<Result<OverviewSummaryDto>>
        GetOverviewSummaryAsync(
            OverviewSummaryFilterDto filter,
            CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<OverviewSummaryDto>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // Scope Resolution
        // (ValidatePeriodFilter + closed-scope guard + materialized
        //  closed period set; failure carries the pinned message -
        //  same helper and same strings as Coverage)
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
            return Result<OverviewSummaryDto>
                .Failure(
                    resolution.Message);
        }

        // =========================================================
        // Narrowing selector existence (pattern:
        // TopLowReportQueries.cs:84-98)
        // =========================================================

        if (filter.TemplateId.HasValue)
        {
            var templateExists =
                await _context.EvaluationTemplates
                    .AsNoTracking()
                    .AnyAsync(
                        x => x.Id == filter.TemplateId.Value,
                        cancellationToken);

            if (!templateExists)
            {
                return Result<OverviewSummaryDto>
                    .Failure(
                        "Template not found.");
            }
        }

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
                return Result<OverviewSummaryDto>
                    .Failure(
                        "Department not found.");
            }
        }

        var periodIds =
            resolution.Data!.Periods
                .Select(p =>
                    p.Id)
                .ToList();

        // =========================================================
        // Row Query (single materialization, no N+1)
        // Approved-only evaluations inside the closed period set
        // whose employee belongs to the Overview population;
        // optionally narrowed to one department / one template.
        // The department dimension comes from the CURRENT employee
        // row (mirrors Trend/DepartmentSummary). NO Template join
        // here - grouping stays on the stored TemplateId column
        // (E4 trap above).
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

        var rowsQuery =
            ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployees.Any(e =>
                        e.Id == x.EmployeeId));

        if (filter.TemplateId.HasValue)
        {
            var templateId =
                filter.TemplateId.Value;

            rowsQuery =
                rowsQuery
                    .Where(x =>
                        x.TemplateId == templateId);
        }

        var rows =
            await rowsQuery
                .Select(x => new
                {
                    x.TemplateId,
                    x.EmployeeId,
                    x.TotalScore
                })
                .ToListAsync(cancellationToken);

        // =========================================================
        // KPI-2 / KPI-3 - true backend counts over the same
        // in-scope row set (row count vs distinct employees).
        // =========================================================

        var totalEvaluations =
            rows.Count;

        var evaluatedEmployees =
            rows
                .Select(x =>
                    x.EmployeeId)
                .Distinct()
                .Count();

        // =========================================================
        // Empty valid scope -> Success with an EMPTY TemplateAverages
        // list (never a 0-valued average entry, Q6.5) and truthful
        // counts 0 (KPI-2/KPI-3).
        // =========================================================

        if (rows.Count == 0)
        {
            return Result<OverviewSummaryDto>
                .Succeeded(
                    new OverviewSummaryDto
                    {
                        TemplateAverages =
                            new List<OverviewTemplateAverageDto>(),

                        TotalEvaluations = 0,

                        EvaluatedEmployees = 0
                    });
        }

        // =========================================================
        // Template labels - ONE EvaluationTemplates-only lookup;
        // IgnoreQueryFilters is scoped to THIS query alone so a
        // soft-deleted template still resolves to its ORIGINAL
        // name (E4/PV9) while the EmployeeEvaluations row query
        // above keeps its global IsDeleted == false filter
        // untouched. Unresolvable id -> TemplateName = null.
        // =========================================================

        var templateIds =
            rows
                .Select(x =>
                    x.TemplateId)
                .Distinct()
                .ToList();

        var templates =
            await _context.EvaluationTemplates
                .IgnoreQueryFilters()
                .Where(t =>
                    templateIds.Contains(t.Id))
                .Select(t => new
                {
                    t.Id,
                    t.Name
                })
                .ToListAsync(cancellationToken);

        var templateNameLookup =
            templates.ToDictionary(
                t =>
                    t.Id,
                t =>
                    t.Name);

        // =========================================================
        // KPI-1 (Q5 equal weight, per template - P13):
        // for each template group: per-employee mean FIRST
        // (RoundScore, 2dp), then the equal-weight mean of those
        // per-employee means (EqualWeightAverageRounded, 2dp).
        // NEVER blends different templates into one average.
        // Ordering: TemplateId ASC.
        // =========================================================

        var templateAverages =
            new List<OverviewTemplateAverageDto>();

        var templateGroups =
            rows
                .GroupBy(x =>
                    x.TemplateId)
                .OrderBy(g =>
                    g.Key);

        foreach (var group in templateGroups)
        {
            var employeeAverages =
                group
                    .GroupBy(x =>
                        x.EmployeeId)
                    .Select(employee =>
                        RoundScore(
                            employee.Average(x =>
                                x.TotalScore)));

            var averageScore =
                EqualWeightAverageRounded(
                    employeeAverages);

            if (averageScore == null)
            {
                // Unreachable: every GroupBy group holds >= 1 row,
                // so EqualWeightAverageRounded never sees an empty
                // sequence here.
                continue;
            }

            var templateId =
                group.Key;

            templateAverages.Add(
                new OverviewTemplateAverageDto
                {
                    TemplateId =
                        templateId,

                    TemplateName =
                        templateNameLookup.TryGetValue(
                                templateId,
                                out var templateName)
                            ? templateName
                            : null,

                    AverageScore =
                        averageScore.Value
                });
        }

        // =========================================================
        // Map -> Response DTO
        // =========================================================

        var dto =
            new OverviewSummaryDto
            {
                TemplateAverages =
                    templateAverages,

                TotalEvaluations =
                    totalEvaluations,

                EvaluatedEmployees =
                    evaluatedEmployees
            };

        // =========================================================
        // Return Result
        // =========================================================

        return Result<OverviewSummaryDto>
            .Succeeded(dto);
    }
}
