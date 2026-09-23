using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;

public interface IJobVacancyService
{
    Task<Result<JobVacancyDto>> CreateAsync(
        CreateJobVacancyDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<JobVacancyDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<JobVacancyListDto>>> GetAllAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<JobVacancyListDto>>> GetDeletedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateJobVacancyDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> RestoreAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> PublishAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> CloseAsync(
        int id,
        CancellationToken cancellationToken = default);
}
