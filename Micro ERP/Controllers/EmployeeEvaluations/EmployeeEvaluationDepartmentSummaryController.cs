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
// Employee Evaluation Department Summary (Overview Group 3)
// Read-only cross-department aggregate for a closed report
// scope. Class-level authorization reuses the established
// HR.EmployeeEvaluation.View permission (no new permission) and
// the action mirrors it, matching EmployeeTopLowReportController.
// The `reports/department-summary` route is claimed by THIS
// controller only - EmployeeEvaluationOverviewController keeps its
// single coverage action untouched.
// =========================================================

[ApiController]
[Route("api/employee-evaluations")]
[Authorize(
    Policy = HRPermissions.EmployeeEvaluation.View)]
public class EmployeeEvaluationDepartmentSummaryController : ControllerBase
{
    // =========================================================
    // Manual composition: DependencyInjection.cs is shared and
    // must not be edited, so the queries object is built here from
    // the already-registered dependencies (TopLow pattern).
    // =========================================================

    private readonly EmployeeEvaluationQueries _queries;

    public EmployeeEvaluationDepartmentSummaryController(
        IApplicationDbContext context,
        IEvaluationCalculationService evaluationCalculationService)
    {
        _queries =
            new EmployeeEvaluationQueries(
                context,
                evaluationCalculationService);
    }


    // =========================================================
    // Department Summary
    // Always HTTP 200 with the Result<T> wrapper in the body -
    // failures (null filter, validation, closed-scope guard) are
    // reported through Result.Success == false, never a 4xx.
    // =========================================================

    [HttpGet("reports/department-summary")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<List<DepartmentSummaryRowDto>>>>
        GetDepartmentSummary(
            [FromQuery] DepartmentSummaryFilterDto filter,
            CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetDepartmentSummaryAsync(
                filter,
                cancellationToken);

        return Ok(result);
    }
}
