using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IPublicApplicationTrackingService
{
    Task<Result<PublicTrackingChallengeRequestResultDto>> RequestChallengeAsync(
        PublicTrackingChallengeRequestDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<PublicApplicationStatusDto>> VerifyAsync(
        PublicTrackingChallengeVerifyDto dto,
        CancellationToken cancellationToken = default);
}
