using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class JobVacancyController : BaseApiController
{
    private readonly IJobVacancyService _jobVacancyService;

    public JobVacancyController(
        IJobVacancyService jobVacancyService)
    {
        _jobVacancyService = jobVacancyService;
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    [HttpGet]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _jobVacancyService.GetAllAsync(
                search,
                pageNumber,
                pageSize,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Get Deleted (Paged)
    // =========================================================

    [HttpGet("deleted")]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Delete)]
    public async Task<IActionResult> GetDeleted(
        [FromQuery] string? search,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _jobVacancyService.GetDeletedAsync(
                search,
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
        Policy = RecruitmentPermissions.JobVacancy.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Create)]
    public async Task<IActionResult> Create(
        CreateJobVacancyDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.CreateAsync(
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
        Policy = RecruitmentPermissions.JobVacancy.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateJobVacancyDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.UpdateAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Delete
    // =========================================================

    [HttpDelete("{id:int}")]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Delete)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.DeleteAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Restore
    // =========================================================

    [HttpPatch("{id:int}/restore")]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Delete)]
    public async Task<IActionResult> Restore(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.RestoreAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Publish
    // =========================================================

    [HttpPost("{id:int}/publish")]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Publish)]
    public async Task<IActionResult> Publish(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.PublishAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Close
    // =========================================================

    [HttpPost("{id:int}/close")]
    [Authorize(
        Policy = RecruitmentPermissions.JobVacancy.Close)]
    public async Task<IActionResult> Close(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobVacancyService.CloseAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }
}
