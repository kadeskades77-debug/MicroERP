using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;

public interface IPublicJobVacancyQueries
{
    Task<PagedResult<JobVacancy>> GetPublishedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<JobVacancy?> GetPublishedByIdAsync(
        int id,
        CancellationToken cancellationToken = default);
}
