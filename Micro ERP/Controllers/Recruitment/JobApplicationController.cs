using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.Applications.DTOs;
using MicroERP.Application.Features.Recruitment.Applications.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class JobApplicationController : BaseApiController
{
    private readonly IJobApplicationService _jobApplicationService;

    public JobApplicationController(
        IJobApplicationService jobApplicationService)
    {
        _jobApplicationService = jobApplicationService;
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    [HttpGet]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int? vacancyId,
        [FromQuery] int? candidateId,
        [FromQuery] ApplicationStatus? status,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _jobApplicationService.GetAllAsync(
                search,
                vacancyId,
                candidateId,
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
        Policy = RecruitmentPermissions.JobApplication.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Apply)]
    public async Task<IActionResult> Create(
        CreateJobApplicationDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.CreateAsync(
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
        Policy = RecruitmentPermissions.JobApplication.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateJobApplicationDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.UpdateAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Start Screening
    // =========================================================

    [HttpPost("{id:int}/screening")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Screen)]
    public async Task<IActionResult> StartScreening(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.StartScreeningAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Screening Passed
    // =========================================================

    [HttpPost("{id:int}/screening/pass")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Screen)]
    public async Task<IActionResult> PassScreening(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.PassScreeningAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Screening On Hold
    // =========================================================

    [HttpPost("{id:int}/screening/on-hold")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Screen)]
    public async Task<IActionResult> OnHoldScreening(
        int id,
        ScreeningDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.OnHoldScreeningAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Return To Submitted
    // =========================================================

    [HttpPost("{id:int}/screening/return")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Screen)]
    public async Task<IActionResult> ReturnToSubmitted(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.ReturnToSubmittedAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Change Status
    // =========================================================

    [HttpPost("{id:int}/status")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Update)]
    public async Task<IActionResult> ChangeStatus(
        int id,
        ChangeStatusDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.ChangeStatusAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Reject
    // =========================================================

    [HttpPost("{id:int}/reject")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Reject)]
    public async Task<IActionResult> Reject(
        int id,
        RejectJobApplicationDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.RejectAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Withdraw
    // =========================================================

    [HttpPost("{id:int}/withdraw")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Withdraw)]
    public async Task<IActionResult> Withdraw(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobApplicationService.WithdrawAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }
}
