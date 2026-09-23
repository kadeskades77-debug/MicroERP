using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Applications.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Applications.Queries;

public class JobApplicationQueries : IJobApplicationQueries
{
    private readonly IApplicationDbContext _context;

    public JobApplicationQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<JobApplication?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .Include(x => x.JobVacancy)
            .Include(x => x.Candidate)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PagedResult<JobApplication>> GetPagedAsync(
        string? search,
        int? vacancyId,
        int? candidateId,
        ApplicationStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.JobApplications
                .AsNoTracking()
                .Include(x => x.JobVacancy)
                .Include(x => x.Candidate)
                .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                x.Candidate.FullName.ToLower().Contains(term) ||
                x.JobVacancy.TitleEn.ToLower().Contains(term) ||
                x.JobVacancy.TitleAr.ToLower().Contains(term) ||
                x.JobVacancy.Code.ToLower().Contains(term));
        }

        if (vacancyId.HasValue && vacancyId.Value > 0)
        {
            query = query.Where(x =>
                x.JobVacancyId == vacancyId.Value);
        }

        if (candidateId.HasValue && candidateId.Value > 0)
        {
            query = query.Where(x =>
                x.CandidateId == candidateId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(x =>
                x.Status == status.Value);
        }

        var totalCount =
            await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items =
            await query
                .OrderByDescending(x => x.AppliedOn)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<JobApplication>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<JobVacancy?> GetVacancyAsync(
        int jobVacancyId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobVacancies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == jobVacancyId,
                cancellationToken);
    }

    public async Task<Candidate?> GetCandidateAsync(
        int candidateId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Candidates
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == candidateId,
                cancellationToken);
    }

    public async Task<bool> ApplicationExistsAsync(
        int jobVacancyId,
        int candidateId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .IgnoreQueryFilters()
            .AnyAsync(
                x => x.JobVacancyId == jobVacancyId &&
                     x.CandidateId == candidateId,
                cancellationToken);
    }
}
