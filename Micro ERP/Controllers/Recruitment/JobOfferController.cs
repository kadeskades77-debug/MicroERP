using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.JobOffers.DTOs;
using MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class JobOfferController : BaseApiController
{
    private readonly IJobOfferService _jobOfferService;

    public JobOfferController(
        IJobOfferService jobOfferService)
    {
        _jobOfferService = jobOfferService;
    }

    // =========================================================
    // Get All (Paged)
    // =========================================================

    [HttpGet]
    [Authorize(
        Policy = RecruitmentPermissions.JobOffer.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int? jobApplicationId,
        [FromQuery] OfferStatus? status,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _jobOfferService.GetAllAsync(
                search,
                jobApplicationId,
                status,
                fromDate,
                toDate,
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
        Policy = RecruitmentPermissions.JobOffer.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.GetByIdAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Create
    // =========================================================

    [HttpPost]
    [Authorize(
        Policy = RecruitmentPermissions.JobOffer.Create)]
    public async Task<IActionResult> Create(
        CreateJobOfferDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.CreateAsync(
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
        Policy = RecruitmentPermissions.JobOffer.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateJobOfferDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.UpdateAsync(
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
        Policy = RecruitmentPermissions.JobOffer.Delete)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.DeleteAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Send
    // =========================================================

    [HttpPost("{id:int}/send")]
    [Authorize(
        Policy = RecruitmentPermissions.JobOffer.Send)]
    public async Task<IActionResult> Send(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.SendAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Accept
    // =========================================================

    [HttpPost("{id:int}/accept")]
    [Authorize(
        Policy = RecruitmentPermissions.OfferApproval.Approve)]
    public async Task<IActionResult> Accept(
        int id,
        OfferDecisionDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.AcceptAsync(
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
        Policy = RecruitmentPermissions.OfferApproval.Reject)]
    public async Task<IActionResult> Reject(
        int id,
        RejectOfferDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.RejectAsync(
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
        Policy = RecruitmentPermissions.JobOffer.Withdraw)]
    public async Task<IActionResult> Withdraw(
        int id,
        OfferDecisionDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _jobOfferService.WithdrawAsync(
                id,
                dto,
                cancellationToken);

        return HandleResult(result);
    }
}
