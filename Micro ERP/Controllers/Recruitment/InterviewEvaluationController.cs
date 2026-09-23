using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;
using MicroERP.Application.Features.Recruitment.Interviews.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InterviewEvaluationController : BaseApiController
{
    private readonly IInterviewEvaluationService
        _evaluationService;

    public InterviewEvaluationController(
        IInterviewEvaluationService evaluationService)
    {
        _evaluationService = evaluationService;
    }

    // =========================================================
    // Get By Id
    // =========================================================

    [HttpGet("{id:int}")]
    [Authorize(
        Policy =
            RecruitmentPermissions.InterviewEvaluation.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _evaluationService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Get By Interview Id
    // =========================================================

    [HttpGet("by-interview/{interviewId:int}")]
    [Authorize(
        Policy =
            RecruitmentPermissions.InterviewEvaluation.View)]
    public async Task<IActionResult> GetByInterviewId(
        int interviewId,
        CancellationToken cancellationToken)
    {
        var result =
            await _evaluationService.GetByInterviewIdAsync(
                interviewId,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy =
            RecruitmentPermissions.InterviewEvaluation.Create)]
    public async Task<IActionResult> Create(
        CreateInterviewEvaluationDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _evaluationService.CreateAsync(
                dto,
                cancellationToken);

        if (!result.Success)
            return HandleResult(result);

        return CreatedAtAction(
            nameof(GetById),
            new
            {
                id = result.Data!.Id
            },
            result);
    }

    // =========================================================
    // Update
    // =========================================================

    [HttpPatch("{id:int}")]
    [Authorize(
        Policy =
            RecruitmentPermissions.InterviewEvaluation.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateInterviewEvaluationDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _evaluationService.UpdateAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }
}
