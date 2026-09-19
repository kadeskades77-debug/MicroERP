using WorkforceHistoryEntity = MicroERP.Domin.Entities.Employees.WorkforceHistory;

namespace MicroERP.Application.Features.WorkforceHistory.Interfaces;

public interface IWorkforceHistoryQueries
{
    Task<WorkforceHistoryEntity?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<List<WorkforceHistoryEntity>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        int year,
        int month,
        int? excludeId = null,
        CancellationToken cancellationToken = default);
}
