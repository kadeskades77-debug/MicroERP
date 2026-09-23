using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Candidates.DTOs;

namespace MicroERP.Application.Features.Recruitment.Candidates.Interfaces;

public interface ICandidateService
{
    Task<Result<CandidateDto>> CreateAsync(
        CreateCandidateDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<CandidateDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<CandidateListDto>>> GetAllAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<CandidateListDto>>> GetDeletedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateCandidateDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result> RestoreAsync(
        int id,
        CancellationToken cancellationToken = default);
}
