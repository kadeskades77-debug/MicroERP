using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeEvaluations;

// =========================================================
// Employee Evaluation Overview
// Read-only HR dashboard surface. Class-level authorization
// reuses the established HR.EmployeeEvaluation.View permission
// for every Overview read endpoint (no new permission).
// =========================================================

[ApiController]
[Route("api/employee-evaluations")]
[Authorize(
    Policy = HRPermissions.EmployeeEvaluation.View)]
public class EmployeeEvaluationOverviewController : ControllerBase
{
    private readonly IEmployeeEvaluationQueries _queries;

    public EmployeeEvaluationOverviewController(
        IEmployeeEvaluationQueries queries)
    {
        _queries = queries;
    }

    // =========================================================
    // Overview endpoints (summary, distribution, department,
    // trends, top/low, detail) are added by the later endpoint
    // phases. Every action must return HTTP 200 with the
    // Result<T> success/failure wrapper inside the body.
    // =========================================================

    // =========================================================
    // Coverage (Group 6 - Q6.3 + PV6 hire proration)
    // =========================================================

    [HttpGet("reports/overview/coverage")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<OverviewCoverageDto>>> GetOverviewCoverage(
        [FromQuery] OverviewCoverageFilterDto filter,
        CancellationToken ct)
    {
        var result =
            await _queries.GetOverviewCoverageAsync(
                filter,
                ct);

        return Ok(result);
    }

    // =========================================================
    // Summary (Group 1 - KPI-1/2/3; KPI-4 Coverage Rate lives
    // on the coverage endpoint per approved decision)
    // =========================================================

    [HttpGet("reports/overview/summary")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<OverviewSummaryDto>>> GetOverviewSummary(
        [FromQuery] OverviewSummaryFilterDto filter,
        CancellationToken ct)
    {
        var result =
            await _queries.GetOverviewSummaryAsync(
                filter,
                ct);

        return Ok(result);
    }

    // =========================================================
    // Distribution (Group 2 - FinalRate buckets, P6
    // independent per-bucket rounding)
    // =========================================================

    [HttpGet("reports/overview/distribution")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<List<OverviewDistributionBucketDto>>>> GetOverviewDistribution(
        [FromQuery] OverviewDistributionFilterDto filter,
        CancellationToken ct)
    {
        var result =
            await _queries.GetOverviewDistributionAsync(
                filter,
                ct);

        return Ok(result);
    }
}
