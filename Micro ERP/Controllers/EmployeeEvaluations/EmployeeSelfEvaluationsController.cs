using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeEvaluations;

[ApiController]
[Route("api/employee-evaluations/self")]
public class EmployeeSelfEvaluationsController : ControllerBase
{
    private readonly IEmployeeSelfEvaluationService _service;

    public EmployeeSelfEvaluationsController(
        IEmployeeSelfEvaluationService service)
    {
        _service = service;
    }


    // =========================================================
    // Get My Self-Evaluation for Period
    // =========================================================

    [HttpGet("period/{periodId:int}")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<EmployeeEvaluationDto>>> GetMySelfEvaluation(
        int periodId,
        CancellationToken ct)
    {
        var result =
            await _service.GetMySelfEvaluationAsync(
                periodId,
                ct);

        return Ok(result);
    }


    // =========================================================
    // Create Self-Evaluation
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<EmployeeEvaluationDto>>> Create(
        CreateEmployeeEvaluationDto dto,
        CancellationToken ct)
    {
        var result =
            await _service.CreateSelfEvaluationAsync(
                dto,
                ct);

        return Ok(result);
    }


    // =========================================================
    // Update Self-Evaluation
    // =========================================================

    [HttpPut("{id:int}")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<EmployeeEvaluationDto>>> Update(
        int id,
        UpdateEmployeeEvaluationDto dto,
        CancellationToken ct)
    {
        var result =
            await _service.UpdateSelfEvaluationAsync(
                id,
                dto,
                ct);

        return Ok(result);
    }


    // =========================================================
    // Submit Self-Evaluation
    // =========================================================

    [HttpPost("{id:int}/submit")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<bool>>> Submit(
        int id,
        CancellationToken ct)
    {
        var result =
            await _service.SubmitSelfEvaluationAsync(
                id,
                ct);

        return Ok(result);
    }
}
