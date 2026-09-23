using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.Candidates.DTOs;
using MicroERP.Application.Features.Recruitment.Candidates.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CandidateController : BaseApiController
{
    private readonly ICandidateService _candidateService;

    public CandidateController(
        ICandidateService candidateService)
    {
        _candidateService = candidateService;
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    [HttpGet]
    [Authorize(
        Policy = RecruitmentPermissions.Candidate.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _candidateService.GetAllAsync(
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
        Policy = RecruitmentPermissions.Candidate.Delete)]
    public async Task<IActionResult> GetDeleted(
        [FromQuery] string? search,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _candidateService.GetDeletedAsync(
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
        Policy = RecruitmentPermissions.Candidate.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _candidateService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = RecruitmentPermissions.Candidate.Create)]
    public async Task<IActionResult> Create(
        CreateCandidateDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _candidateService.CreateAsync(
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
        Policy = RecruitmentPermissions.Candidate.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateCandidateDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _candidateService.UpdateAsync(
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
        Policy = RecruitmentPermissions.Candidate.Delete)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _candidateService.DeleteAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Restore
    // =========================================================

    [HttpPatch("{id:int}/restore")]
    [Authorize(
        Policy = RecruitmentPermissions.Candidate.Delete)]
    public async Task<IActionResult> Restore(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _candidateService.RestoreAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }
}
