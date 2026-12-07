using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IPublicJobApplicationService
{
    Task<Result<PublicApplyResultDto>> ApplyAsync(
        PublicApplyDto dto,
        CancellationToken cancellationToken = default);
}
