using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.WorkforceHistory.Interfaces;
using Microsoft.EntityFrameworkCore;
using WorkforceHistoryEntity = MicroERP.Domin.Entities.Employees.WorkforceHistory;

namespace MicroERP.Application.Features.WorkforceHistory.Queries;

public class WorkforceHistoryQueries : IWorkforceHistoryQueries
{
    private readonly IApplicationDbContext _context;

    public WorkforceHistoryQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<WorkforceHistoryEntity?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkforceHistories
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<List<WorkforceHistoryEntity>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkforceHistories
            .AsNoTracking()
            .OrderBy(x => x.Year)
            .ThenBy(x => x.Month)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ExistsAsync(
        int year,
        int month,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkforceHistories
            .AnyAsync(x =>
                x.Year == year &&
                x.Month == month &&
                (!excludeId.HasValue || x.Id != excludeId.Value),
                cancellationToken);
    }
}
