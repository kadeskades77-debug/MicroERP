using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.WorkforceHistory.DTOs;

namespace MicroERP.Application.Features.WorkforceHistory.Interfaces;

public interface IWorkforceHistoryService
{
    Task<Result<WorkforceHistoryDto>> CreateAsync(
        CreateWorkforceHistoryDto dto,
        CancellationToken cancellationToken = default);

    Task<Result<WorkforceHistoryDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Result<List<WorkforceHistoryListDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(
        int id,
        UpdateWorkforceHistoryDto dto,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default);
}
