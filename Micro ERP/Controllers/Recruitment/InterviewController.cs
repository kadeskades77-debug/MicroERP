using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.Interviews.DTOs;
using MicroERP.Application.Features.Recruitment.Interviews.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InterviewController : BaseApiController
{
    private readonly IInterviewService _interviewService;

    public InterviewController(
        IInterviewService interviewService)
    {
        _interviewService = interviewService;
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    [HttpGet]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int? jobApplicationId,
        [FromQuery] int? interviewerEmployeeId,
        [FromQuery] InterviewStatus? status,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _interviewService.GetAllAsync(
                search,
                jobApplicationId,
                interviewerEmployeeId,
                status,
                pageNumber,
                pageSize,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Get By Id
    // =========================================================

    [HttpGet("{id:int}")]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create (Schedule)
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.Schedule)]
    public async Task<IActionResult> Create(
        CreateInterviewDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.CreateAsync(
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
        Policy = RecruitmentPermissions.Interview.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateInterviewDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.UpdateAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Reschedule
    // =========================================================

    [HttpPost("{id:int}/reschedule")]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.Update)]
    public async Task<IActionResult> Reschedule(
        int id,
        RescheduleInterviewDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.RescheduleAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Cancel
    // =========================================================

    [HttpPost("{id:int}/cancel")]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.Cancel)]
    public async Task<IActionResult> Cancel(
        int id,
        CancelInterviewDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.CancelAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Complete
    // =========================================================

    [HttpPost("{id:int}/complete")]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.Complete)]
    public async Task<IActionResult> Complete(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.CompleteAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // No Show
    // =========================================================

    [HttpPost("{id:int}/noshow")]
    [Authorize(
        Policy = RecruitmentPermissions.Interview.Complete)]
    public async Task<IActionResult> NoShow(
        int id,
        NoShowInterviewDto? dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _interviewService.NoShowAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }
}
