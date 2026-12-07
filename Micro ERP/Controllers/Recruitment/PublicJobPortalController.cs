using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Application.Features.Recruitment.PublicCareers.Services;
using MicroERP.API.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[AllowAnonymous]
public class PublicJobPortalController : BaseApiController
{
    private readonly IPublicJobVacancyService _publicJobVacancyService;
    private readonly IPublicJobApplicationService _publicJobApplicationService;
    private readonly IPublicApplicationTrackingService _publicApplicationTrackingService;

    public PublicJobPortalController(
        IPublicJobVacancyService publicJobVacancyService,
        IPublicJobApplicationService publicJobApplicationService,
        IPublicApplicationTrackingService publicApplicationTrackingService)
    {
        _publicJobVacancyService = publicJobVacancyService;
        _publicJobApplicationService = publicJobApplicationService;
        _publicApplicationTrackingService = publicApplicationTrackingService;
    }

    // =========================================================
    // Get Published Vacancies
    // =========================================================

    [HttpGet("vacancies")]
    [EnableRateLimiting(PublicRateLimiting.ReadPolicyName)]
    public async Task<IActionResult> GetVacancies(
        [FromQuery] string? search,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _publicJobVacancyService.GetPublishedVacanciesAsync(
                search,
                pageNumber,
                pageSize,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Get Published Vacancy By Id
    // =========================================================

    [HttpGet("vacancies/{id:int}")]
    [EnableRateLimiting(PublicRateLimiting.ReadPolicyName)]
    public async Task<IActionResult> GetVacancy(
        int id,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _publicJobVacancyService.GetPublishedVacancyAsync(
                id,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Submit Application
    // =========================================================

    [HttpPost("applications")]
    [EnableRateLimiting(PublicRateLimiting.ApplyPolicyName)]
    public async Task<IActionResult> SubmitApplication(
        [FromForm] PublicApplyDto? dto,
        CancellationToken cancellationToken = default)
    {
        if (dto is null)
        {
            return HandleResult(
                Result.Failure(
                    "Application data is required."));
        }

        var result =
            await _publicJobApplicationService.ApplyAsync(
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Request Tracking Challenge (email ownership verification)
    // =========================================================

    [HttpPost("tracking/challenges")]
    [EnableRateLimiting(PublicRateLimiting.TrackingChallengePolicyName)]
    public async Task<IActionResult> RequestTrackingChallenge(
        [FromBody] PublicTrackingChallengeRequestDto? dto,
        CancellationToken cancellationToken = default)
    {
        if (dto is null)
        {
            return HandleResult(
                Result<PublicTrackingChallengeRequestResultDto>.Failure(
                    PublicApplicationTrackingService
                        .RequestValidationMessage));
        }

        var result =
            await _publicApplicationTrackingService.RequestChallengeAsync(
                dto,
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Verify Tracking Challenge (returns safe status snapshot)
    // =========================================================

    [HttpPost("tracking/verify")]
    [EnableRateLimiting(PublicRateLimiting.TrackingVerifyPolicyName)]
    public async Task<IActionResult> VerifyTrackingChallenge(
        [FromBody] PublicTrackingChallengeVerifyDto? dto,
        CancellationToken cancellationToken = default)
    {
        if (dto is null)
        {
            return HandleResult(
                Result<PublicApplicationStatusDto>.Failure(
                    PublicApplicationTrackingService
                        .VerificationGenericFailureMessage));
        }

        var result =
            await _publicApplicationTrackingService.VerifyAsync(
                dto,
                cancellationToken);

        return HandleResult(result);
    }
}
