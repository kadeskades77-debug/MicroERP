using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.Queries;

public partial class EmployeeEvaluationQueries
{
    // =========================================================
    // Evaluation Coverage (Overview Group 6 - Q6.3 + PV6)
    // Thin orchestration over the shared Overview helpers:
    // ResolveOverviewScopeAsync validates the filter and runs the
    // closed-scope guard (D2) before any row query, then
    // ComputeOverviewCoverageAsync supplies the Q6.3 + PV6
    // aggregate (Approved-only numerator, IsActive population with
    // no EmployeeStatus condition, hire-prorated opportunities,
    // null CompletionRate when the denominator is 0 per Q6.5).
    // No From-To dates (D5), no status parameter, no catch-all
    // error swallowing - consistent with the report partials.
    // =========================================================

    public async Task<Result<OverviewCoverageDto>>
        GetOverviewCoverageAsync(
            OverviewCoverageFilterDto filter,
            CancellationToken ct = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter == null)
        {
            return Result<OverviewCoverageDto>
                .Failure(
                    "Report filter is required.");
        }

        // =========================================================
        // Scope Resolution
        // (period validation + closed-scope guard + materialized
        //  closed period set; failure carries the pinned message)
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
                ct);

        if (!resolution.Success)
        {
            return Result<OverviewCoverageDto>
                .Failure(
                    resolution.Message);
        }

        // =========================================================
        // Coverage Aggregation (Q6.3 + PV6)
        // =========================================================

        var aggregate =
            await ComputeOverviewCoverageAsync(
                resolution.Data!.Periods,
                ct);

        // =========================================================
        // Map Aggregate -> Response DTO
        // =========================================================

        var dto =
            new OverviewCoverageDto
            {
                EligibleEmployees =
                    aggregate.EligibleEmployees,

                ClosedPeriodsInScope =
                    aggregate.ClosedPeriodsInScope,

                Opportunities =
                    aggregate.Opportunities,

                CoveredOpportunities =
                    aggregate.CoveredOpportunities,

                CompletionRate =
                    aggregate.CompletionRate,

                UniqueEmployeesEvaluated =
                    aggregate.UniqueEmployeesEvaluated
            };

        // =========================================================
        // Return Result
        // =========================================================

        return Result<OverviewCoverageDto>
            .Succeeded(dto);
    }
}
