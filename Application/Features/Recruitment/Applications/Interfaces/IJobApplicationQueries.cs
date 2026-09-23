using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Applications.Interfaces;

public interface IJobApplicationQueries
{
    Task<JobApplication?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<JobApplication>> GetPagedAsync(
        string? search,
        int? vacancyId,
        int? candidateId,
        ApplicationStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<JobVacancy?> GetVacancyAsync(
        int jobVacancyId,
        CancellationToken cancellationToken = default);

    Task<Candidate?> GetCandidateAsync(
        int candidateId,
        CancellationToken cancellationToken = default);

    Task<bool> ApplicationExistsAsync(
        int jobVacancyId,
        int candidateId,
        CancellationToken cancellationToken = default);
}
