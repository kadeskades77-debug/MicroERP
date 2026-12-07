using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IPublicJobVacancyService
{
    Task<Result<PagedResult<PublicJobVacancyListDto>>> GetPublishedVacanciesAsync(
        string? search,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<Result<PublicJobVacancyDetailDto>> GetPublishedVacancyAsync(
        int id,
        CancellationToken cancellationToken = default);
}
