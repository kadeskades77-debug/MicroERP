using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Candidates.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Candidates.Queries;

public class CandidateQueries : ICandidateQueries
{
    private readonly IApplicationDbContext _context;

    public CandidateQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Candidate?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Candidates
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PagedResult<Candidate>> GetPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.Candidates
                .AsNoTracking()
                .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                x.FullName.ToLower().Contains(term) ||
                (x.Email != null && x.Email.ToLower().Contains(term)) ||
                (x.Phone != null && x.Phone.ToLower().Contains(term)) ||
                (x.CurrentTitle != null && x.CurrentTitle.ToLower().Contains(term)));
        }

        var totalCount =
            await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items =
            await query
                .OrderBy(x => x.FullName)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<Candidate>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<PagedResult<Candidate>> GetDeletedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.Candidates
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(x => x.IsDeleted)
                .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                x.FullName.ToLower().Contains(term) ||
                (x.Email != null && x.Email.ToLower().Contains(term)) ||
                (x.Phone != null && x.Phone.ToLower().Contains(term)) ||
                (x.CurrentTitle != null && x.CurrentTitle.ToLower().Contains(term)));
        }

        var totalCount =
            await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items =
            await query
                .OrderBy(x => x.FullName)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<Candidate>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<bool> EmailExistsAsync(
        string email,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLower();

        return await _context.Candidates
            .IgnoreQueryFilters()
            .AnyAsync(
                x => x.Email != null &&
                     x.Email.ToLower() == normalized &&
                     (!excludeId.HasValue || x.Id != excludeId.Value),
                cancellationToken);
    }

    public async Task<bool> HasNonTerminalApplicationAsync(
        int candidateId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .AnyAsync(
                x => x.CandidateId == candidateId &&
                     x.Status != ApplicationStatus.Hired &&
                     x.Status != ApplicationStatus.Rejected &&
                     x.Status != ApplicationStatus.Withdrawn &&
                     x.Status != ApplicationStatus.Cancelled,
                cancellationToken);
    }
}
