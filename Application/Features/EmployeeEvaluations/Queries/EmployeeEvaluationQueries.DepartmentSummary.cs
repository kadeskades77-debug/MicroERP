using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

// =========================================================
// Department Summary (Overview Group 3 - Phase B)
// Cross-department aggregates for a closed report scope: one row
// per {DepartmentId, TemplateId} pair over Approved evaluations
// whose employee is inside the Overview population.
// Binding decisions reused from the Overview P1 helpers:
//   - Approved-only (D1/Q3) via ApplyOverviewApprovedOnly;
//   - closed-scope guard + period materialization (D2) via
//     ResolveOverviewScopeAsync (which also runs ValidatePeriodFilter,
//     so Month-required-for-Monthly fails before any row query);
//   - population IsActive == true with NO EmployeeStatus condition
//     and the model-wide IsDeleted == false filter (D7/Q4);
//   - Math.Round(x, 2) rounding (R6) through RoundScore /
//     EqualWeightAverageRounded;
//   - null (never a numeric 0) for an empty numeric (Q6.5).
// Structure: ONE materialized query (no per-department loop, no
// N+1 - design §16 "per-department loop hazard"), then the
// grouping runs in memory over that single projection.
//
// P5 (include-vs-omit departments with zero in-scope evaluations)
// is RESOLVED - Option A (include), Approved Decision 2026-11-19
// (design §16 P5 / §3.6): every eligible department (IsActive ==
// true; IsDeleted == false via the model-wide filter) appears even
// with zero qualifying rows. A zero-evaluation department carries
// EvaluatedCount = 0, AverageScore = null and FinalRate = null -
// never a fabricated numeric 0 - with TemplateId = 0 (no-template
// sentinel; real template ids start at 1) so the {DepartmentId,
// TemplateId} row shape stays intact, and it sorts AFTER every
// template set. A truthful computed 0 still surfaces as 0 (Q6.5).
// Guard/validation failures remain Result.Failure; zero evaluation
// data no longer empties the payload - it returns the eligible
// department rows as null-metrics (no failure, no zero-fill).
// =========================================================

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Department Summary
    // =========================================================

    public async Task<Result<List<DepartmentSummaryRowDto>>>
        GetDepartmentSummaryAsync(
            DepartmentSummaryFilterDto filter,
            CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<List<DepartmentSummaryRowDto>>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // Scope Resolution
        // (period validation + closed-scope guard + materialized
        //  closed period set; failure carries the pinned message)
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
            return Result<List<DepartmentSummaryRowDto>>
                .Failure(
                    resolution.Message);
        }

        var periodIds =
            resolution.Data!.Periods
                .Select(p =>
                    p.Id)
                .ToList();

        // =========================================================
        // Single Query (no N+1)
        // Approved-only evaluations inside the closed period set
        // whose employee belongs to the Overview population; the
        // department dimension is projected from the CURRENT
        // employee row, so a transfer moves the employee to the
        // new department. Both sub-queries are AsNoTracking and
        // mirror ComputeOverviewCoverageAsync exactly.
        // =========================================================

        var eligibleEmployees =
            ApplyOverviewEligibleEmployees(
                _context.Employees.AsNoTracking());

        var materialized =
            await ApplyOverviewApprovedOnly(
                    _context.EmployeeEvaluations
                        .AsNoTracking())
                .Where(x =>
                    periodIds.Contains(x.PeriodId) &&
                    eligibleEmployees.Any(e =>
                        e.Id == x.EmployeeId))
                .Select(x => new
                {
                    x.Employee.DepartmentId,

                    DepartmentName =
                        x.Employee.Department.NameEn,

                    x.TemplateId,
                    x.EmployeeId,
                    x.TotalScore
                })
                .ToListAsync(cancellationToken);

        // =========================================================
        // In-Memory Aggregation (repo-dominant pattern)
        // Per-employee means FIRST, then the equal-weight mean of
        // those means - a row-level average would let an employee
        // with two evaluations outweigh an employee with one.
        // EvaluatedCount = distinct employees in the group.
        // =========================================================

        var rows =
            materialized
                .GroupBy(x => new
                {
                    x.DepartmentId,
                    x.TemplateId
                })
                .Select(group =>
                {
                    var employeeAverages =
                        group
                            .GroupBy(x => x.EmployeeId)
                            .Select(employee =>
                                RoundScore(
                                    employee.Average(
                                        x => x.TotalScore)));

                    var averageScore =
                        EqualWeightAverageRounded(
                            employeeAverages);

                    return new DepartmentSummaryRowDto
                    {
                        DepartmentId =
                            group.Key.DepartmentId,

                        DepartmentName =
                            group
                                .Select(x => x.DepartmentName)
                                .First(),

                        TemplateId =
                            group.Key.TemplateId,

                        EvaluatedCount =
                            group
                                .Select(x => x.EmployeeId)
                                .Distinct()
                                .Count(),

                        AverageScore =
                            averageScore,

                        // Derived rate - null exactly when
                        // AverageScore is null.
                        FinalRate =
                            averageScore.HasValue
                                ? _evaluationCalculationService
                                    .CalculateFinalRate(
                                        averageScore.Value)
                                : (FinalRate?)null
                    };
                })
                .ToList();

        // =========================================================
        // P5 Option A: append zero-evaluation departments -
        // eligible departments with no qualifying row above. One
        // row per department (no template association -> TemplateId
        // 0), EvaluatedCount 0, null performance metrics. The
        // evaluated-row universe above is unchanged (it may also
        // contain a department that is no longer IsActive - data
        // already produced is never hidden retroactively).
        // =========================================================

        var eligibleDepartments =
            await _context.Departments
                .AsNoTracking()
                .Where(d =>
                    d.IsActive)
                .Select(d =>
                    new
                    {
                        d.Id,
                        d.NameEn
                    })
                .ToListAsync(cancellationToken);

        var evaluatedDepartmentIds =
            materialized
                .Select(x =>
                    x.DepartmentId)
                .ToHashSet();

        rows.AddRange(
            eligibleDepartments
                .Where(d =>
                    !evaluatedDepartmentIds.Contains(d.Id))
                .Select(d =>
                    new DepartmentSummaryRowDto
                    {
                        DepartmentId =
                            d.Id,

                        DepartmentName =
                            d.NameEn,

                        TemplateId =
                            0,

                        EvaluatedCount =
                            0,

                        AverageScore =
                            null,

                        FinalRate =
                            null
                    }));

        // =========================================================
        // Ordering: real-template sets first - TemplateId ASC,
        // then inside each set AverageScore DESC with nulls last,
        // DepartmentName ASC, DepartmentId ASC - and the
        // TemplateId == 0 (no-template) set LAST, name then id
        // within it (all of its metrics are null).
        // =========================================================

        var ordered =
            rows
                .OrderBy(row =>
                    row.TemplateId == 0 ? 1 : 0)
                .ThenBy(row =>
                    row.TemplateId)
                .ThenBy(row =>
                    row.AverageScore.HasValue ? 0 : 1)
                .ThenByDescending(row =>
                    row.AverageScore)
                .ThenBy(row =>
                    row.DepartmentName)
                .ThenBy(row =>
                    row.DepartmentId)
                .ToList();

        // =========================================================
        // Valid scope -> Success; with zero evaluation rows the
        // payload still carries every eligible department as a
        // null-metrics row (P5 Option A), never a failure and
        // never a zero-filled score.
        // =========================================================

        return Result<List<DepartmentSummaryRowDto>>
            .Succeeded(ordered);
    }
}
