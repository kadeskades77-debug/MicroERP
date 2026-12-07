using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeEvaluations;

// =========================================================
// Employee Evaluation Period Comparison (Overview Group 4)
// Read-only current-vs-previous closed-period comparison over
// same-template results. Class-level authorization reuses the
// established HR.EmployeeEvaluation.View permission (no new
// permission) and the action mirrors it, matching
// EmployeeEvaluationTrendReportController /
// EmployeeEvaluationDepartmentSummaryController. The
// `reports/period-comparison` route is claimed by THIS
// controller only - EmployeeEvaluationOverviewController keeps
// its three pinned actions untouched (pinned to exactly
// ["GetOverviewCoverage", "GetOverviewDistribution",
// "GetOverviewSummary"] by its authorization tests).
// =========================================================

[ApiController]
[Route("api/employee-evaluations")]
[Authorize(
    Policy = HRPermissions.EmployeeEvaluation.View)]
public class EmployeeEvaluationPeriodComparisonController : ControllerBase
{
    // =========================================================
    // Manual composition: DependencyInjection.cs is shared and
    // must not be edited, so the queries object is built here
    // from the already-registered dependencies (Trend pattern,
    // EmployeeEvaluationTrendReportController.cs:39-49).
    // GetPeriodComparisonAsync is intentionally NOT part of
    // IEmployeeEvaluationQueries.
    // =========================================================

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationPeriodComparisonController(
        IApplicationDbContext context,
        IEvaluationCalculationService evaluationCalculationService)
    {
        _queries =
            new EmployeeEvaluationQueries(
                context,
                evaluationCalculationService);
    }


    // =========================================================
    // Period Comparison
    // Always HTTP 200 with the Result<T> wrapper in the body -
    // failures (null filter, validation, closed-scope guard,
    // missing previous period) are reported through
    // Result.Success == false, never a 4xx.
    // =========================================================

    [HttpGet("reports/period-comparison")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<PeriodComparisonDto>>>
        GetPeriodComparison(
            [FromQuery] PeriodComparisonFilterDto filter,
            CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetPeriodComparisonAsync(
                filter,
                cancellationToken);

        return Ok(result);
    }
}
