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
// Employee Evaluation Trend Report (Overview Group 4 - Phase B)
// Read-only org-wide/department trend series over closed
// periods. Class-level authorization reuses the established
// HR.EmployeeEvaluation.View permission (no new permission) and
// the action mirrors it, matching
// EmployeeEvaluationOverviewController / EmployeeTopLowReport
// Controller. The `reports/trend` route is claimed by THIS
// controller only - EmployeeEvaluationOverviewController keeps
// its single coverage action untouched (pinned to exactly
// ["GetOverviewCoverage"] by its authorization tests).
// =========================================================

[ApiController]
[Route("api/employee-evaluations")]
[Authorize(
    Policy = HRPermissions.EmployeeEvaluation.View)]
public class EmployeeEvaluationTrendReportController : ControllerBase
{
    // =========================================================
    // Manual composition: DependencyInjection.cs is shared and
    // must not be edited, so the queries object is built here
    // from the already-registered dependencies (TopLow pattern,
    // EmployeeTopLowReportController.cs:17-37). GetTrendAsync is
    // intentionally NOT part of IEmployeeEvaluationQueries.
    // =========================================================

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationTrendReportController(
        IApplicationDbContext context,
        IEvaluationCalculationService evaluationCalculationService)
    {
        _queries =
            new EmployeeEvaluationQueries(
                context,
                evaluationCalculationService);
    }


    // =========================================================
    // Trend Report
    // Always HTTP 200 with the Result<T> wrapper in the body -
    // failures (null filter, relaxed validation, missing
    // department, closed-scope guard) are reported through
    // Result.Success == false, never a 4xx.
    // =========================================================

    [HttpGet("reports/trend")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<List<TrendPointDto>>>>
        GetTrend(
            [FromQuery] TrendReportFilterDto filter,
            CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetTrendAsync(
                filter,
                cancellationToken);

        return Ok(result);
    }
}
