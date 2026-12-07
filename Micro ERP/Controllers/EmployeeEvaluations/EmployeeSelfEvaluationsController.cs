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
    private readonly IEvaluationPeriodService _periodService;
    private readonly IEvaluationTemplateService _templateService;

    public EmployeeSelfEvaluationsController(
        IEmployeeSelfEvaluationService service,
        IEvaluationPeriodService periodService,
        IEvaluationTemplateService templateService)
    {
        _service = service;
        _periodService = periodService;
        _templateService = templateService;
    }


    // =========================================================
    // Get Evaluation Templates (Self-Evaluation Discovery)
    // =========================================================

    [HttpGet("templates")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<List<EvaluationTemplateDto>>>> GetTemplates(
        CancellationToken ct)
    {
        var result =
            await _templateService.GetAllAsync(
                ct);

        return Ok(result);
    }


    // =========================================================
    // Get Evaluation Template By Id (Self-Evaluation Discovery)
    // =========================================================

    [HttpGet("templates/{id:int}")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<EvaluationTemplateDto>>> GetTemplateById(
        int id,
        CancellationToken ct)
    {
        var result =
            await _templateService.GetByIdAsync(
                id,
                ct);

        return Ok(result);
    }


    // =========================================================
    // Get Evaluation Periods (Self-Evaluation Discovery)
    // =========================================================

    [HttpGet("periods")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.SelfEvaluate)]
    public async Task<ActionResult<Result<List<EvaluationPeriodDto>>>> GetPeriods(
        CancellationToken ct)
    {
        var result =
            await _periodService.GetAllAsync(
                ct);

        return Ok(result);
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
