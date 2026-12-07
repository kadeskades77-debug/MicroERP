using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Queries;

public class PublicJobVacancyQueries : IPublicJobVacancyQueries
{
    private readonly IApplicationDbContext _context;

    public PublicJobVacancyQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<PagedResult<JobVacancy>> GetPublishedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.JobVacancies
                .AsNoTracking()
                .Include(x => x.Department)
                .Include(x => x.Position)
                .Where(x =>
                    x.Status == VacancyStatus.Published &&
                    (x.ExpiresOn == null ||
                     x.ExpiresOn > DateTime.UtcNow));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                x.Code.ToLower().Contains(term) ||
                x.TitleEn.ToLower().Contains(term) ||
                x.TitleAr.ToLower().Contains(term));
        }

        var totalCount =
            await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items =
            await query
                .OrderBy(x => x.TitleEn)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<JobVacancy>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<JobVacancy?> GetPublishedByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobVacancies
            .AsNoTracking()
            .Include(x => x.Department)
            .Include(x => x.Position)
            .FirstOrDefaultAsync(
                x =>
                    x.Id == id &&
                    x.Status == VacancyStatus.Published &&
                    (x.ExpiresOn == null ||
                     x.ExpiresOn > DateTime.UtcNow),
                cancellationToken);
    }
}
