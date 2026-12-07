using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Queries;

public class JobVacancyQueries : IJobVacancyQueries
{
    private readonly IApplicationDbContext _context;

    public JobVacancyQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<JobVacancy?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobVacancies
            .Include(x => x.Department)
            .Include(x => x.Position)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PagedResult<JobVacancy>> GetPagedAsync(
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
                .AsQueryable();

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

    public async Task<PagedResult<JobVacancy>> GetDeletedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.JobVacancies
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(x => x.IsDeleted)
                .Include(x => x.Department)
                .Include(x => x.Position)
                .AsQueryable();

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

    public async Task<bool> CodeExistsAsync(
        string code,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobVacancies
            .IgnoreQueryFilters()
            .AnyAsync(
                x => x.Code == code &&
                     (!excludeId.HasValue || x.Id != excludeId.Value),
                cancellationToken);
    }

    public async Task<bool> DepartmentExistsAsync(
        int departmentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Departments
            .AnyAsync(x => x.Id == departmentId, cancellationToken);
    }

    public async Task<bool> PositionExistsAsync(
        int positionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Positions
            .AnyAsync(x => x.Id == positionId, cancellationToken);
    }

    public async Task<bool> EmployeeExistsAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Employees
            .AnyAsync(x => x.Id == employeeId, cancellationToken);
    }
}
