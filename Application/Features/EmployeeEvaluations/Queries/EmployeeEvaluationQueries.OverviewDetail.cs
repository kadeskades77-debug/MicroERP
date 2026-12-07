// =========================================================
// Overview Detail (Group 7) - FILTER VALIDATION / GUARD
// WIRING ONLY. Window 3, 2026-11-19.
//
// P14 (detail row granularity - per-employee aggregated rows
// vs raw employee-period evaluation rows) is
// BLOCKED - Awaiting Explicit User Decision; the user chose
// Option 3 - Keep blocked (design doc section 16 register row
// P14; section 7.2 "Implementation note (Window 3, 2026-11-19)
// - P14 handling"). Option 1 remains "Recommended Proposal -
// Not Approved" and Option 2 "Alternative Proposal - Not
// Approved"; neither may be implemented or implied.
//
// WHAT THIS FILE CONTAINS (P14-independent only):
//   - one public method, ValidateOverviewDetailFilterAsync,
//     returning a non-generic Result that wires together:
//       (a) null-filter rejection ("Report filter is required."
//           - same string as the Coverage/report queries),
//       (b) TemplateId existence check ("Template not found.")
//           mirroring TopLowReportQueries.cs:84-98,
//       (c) DepartmentId existence check ("Department not
//           found.") - same pattern,
//       (d) period narrowing (ValidatePeriodFilter) +
//           closed-period guard (EnsureReportScopeIsClosedAsync)
//           + approved-scope materialization by delegating to
//           the EXISTING private helper ResolveOverviewScopeAsync
//           (OverviewCommon.cs) and discarding its returned
//           scope value - its failures (missing period / not
//           closed / future period) propagate verbatim as the
//           pinned ReportScope message set.
//   - This wires filter validation + the D2 closed guard +
//     approved-scope invariants WITHOUT any row projection, so
//     the future detail query inherits the invariants the moment
//     P14 is approved.
//
// DEFERRED UNTIL EXPLICIT P14 APPROVAL - must NOT be created,
// implemented, or implied from this file:
//   - detail Row DTO (OverviewDetailRowDto)
//   - any query projection committing to per-employee vs
//     per-evaluation-row granularity
//   - aggregation/grouping logic under either granularity option
//   - TotalScore calculation/mapping
//   - final PeriodLabel semantics
//   - TotalCount semantics
//   - paging logic/execution (PageNumber/PageSize are carried
//     on the filter DTO per the provisional section 7.2 shape
//     but are deliberately NOT consumed here)
//   - public GetOverviewDetailAsync query method
//   - IEmployeeEvaluationQueries interface registration
//   - EmployeeEvaluationOverviewController action
//   - authorization action wiring using HR.EmployeeEvaluation.View
//
// Ownership: this file is new and Window-3-owned. It edits NO
// protected file (OverviewCommon.cs, OverviewCoverage.cs,
// EmployeeEvaluationQueries.cs, IEmployeeEvaluationQueries.cs,
// ReportScope.cs, controllers, DependencyInjection.cs are all
// untouched) and registers nothing in DI.
// =========================================================

using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Overview Detail Filter Validation (P14-independent)
    // Validation and closed-period/approved-scope guard wiring
    // only. Deliberately returns non-generic Result: no row
    // shape, no TotalCount, no paging - all blocked by P14.
    // =========================================================

    public async Task<Result> ValidateOverviewDetailFilterAsync(
        OverviewDetailFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        // =========================================================
        // (a) Null Filter
        // =========================================================

        if (filter == null)
        {
            return Result.Failure(
                "Report filter is required.");
        }

        // =========================================================
        // (b) TemplateId Existence
        // (pattern: TopLowReportQueries.cs:84-98)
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
                return Result.Failure(
                    "Template not found.");
            }
        }

        // =========================================================
        // (c) DepartmentId Existence
        // (pattern: TopLowReportQueries.cs:84-98,
        //  DepartmentReport.cs:75-79)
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
                return Result.Failure(
                    "Department not found.");
            }
        }

        // =========================================================
        // (d) Period Narrowing + Closed-Period Guard
        // Delegate to the existing private helper
        // (ValidatePeriodFilter -> EnsureReportScopeIsClosedAsync
        // -> closed period materialization). Its scope value is
        // DISCARDED here - this method must not commit to any
        // row granularity, TotalCount, PeriodLabel or paging
        // semantics (P14 blocked). Failures propagate verbatim:
        //   - ValidatePeriodFilter messages (month/period
        //     mismatch, out-of-range enum, missing selector)
        //   - ReportScope messages (missing period / not closed
        //     / future period)
        // =========================================================

        var scope =
            new OverviewPeriodScope(
                filter.Year,
                filter.Period,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        var resolution =
            await ResolveOverviewScopeAsync(
                scope,
                cancellationToken);

        if (!resolution.Success)
        {
            return Result.Failure(
                resolution.Message);
        }

        // Approved-scope invariants (D2 closed guard + period
        // narrowing) are now satisfied; the resolved scope and
        // its closed period rows are intentionally not used for
        // any projection - that is deferred until P14 approval.

        return Result.Succeeded();
    }
}
