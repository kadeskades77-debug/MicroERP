using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.Candidates.Interfaces;

public interface ICandidateQueries
{
    Task<Candidate?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<Candidate>> GetPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<PagedResult<Candidate>> GetDeletedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(
        string email,
        int? excludeId = null,
        CancellationToken cancellationToken = default);

    Task<bool> HasNonTerminalApplicationAsync(
        int candidateId,
        CancellationToken cancellationToken = default);
}
