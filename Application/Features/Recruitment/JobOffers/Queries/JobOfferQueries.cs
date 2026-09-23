using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.JobOffers.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobOffers.Queries;

public class JobOfferQueries : IJobOfferQueries
{
    private readonly IApplicationDbContext _context;

    public JobOfferQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<JobOffer?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobOffers
            .Include(x => x.JobApplication)
                .ThenInclude(x => x.JobVacancy)
            .Include(x => x.JobApplication)
                .ThenInclude(x => x.Candidate)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PagedResult<JobOffer>> GetPagedAsync(
        string? search,
        int? jobApplicationId,
        OfferStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.JobOffers
                .AsNoTracking()
                .Include(x => x.JobApplication)
                    .ThenInclude(x => x.JobVacancy)
                .Include(x => x.JobApplication)
                    .ThenInclude(x => x.Candidate)
                .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                x.JobApplication.Candidate.FullName
                    .ToLower()
                    .Contains(term) ||
                x.JobApplication.JobVacancy.TitleEn
                    .ToLower()
                    .Contains(term) ||
                x.JobApplication.JobVacancy.TitleAr
                    .ToLower()
                    .Contains(term) ||
                x.JobApplication.JobVacancy.Code
                    .ToLower()
                    .Contains(term));
        }

        if (jobApplicationId.HasValue && jobApplicationId.Value > 0)
        {
            query = query.Where(x =>
                x.JobApplicationId == jobApplicationId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(x =>
                x.Status == status.Value);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value.Date;

            query = query.Where(x =>
                x.ExpiryDate != null &&
                x.ExpiryDate.Value >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value.Date;

            query = query.Where(x =>
                x.ExpiryDate != null &&
                x.ExpiryDate.Value <= to);
        }

        var totalCount =
            await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items =
            await query
                .OrderByDescending(x => x.CreatedOn)
                .ThenByDescending(x => x.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<JobOffer>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<JobApplication?> GetApplicationAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .Include(x => x.JobVacancy)
            .Include(x => x.Candidate)
            .FirstOrDefaultAsync(
                x => x.Id == jobApplicationId,
                cancellationToken);
    }

    public async Task<bool> HasActiveOfferAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobOffers
            .AnyAsync(
                x => x.JobApplicationId == jobApplicationId &&
                     (x.Status == OfferStatus.Draft ||
                      x.Status == OfferStatus.Sent),
                cancellationToken);
    }

    public async Task<InterviewRecommendation?>
        GetLatestRecommendationAsync(
            int jobApplicationId,
            CancellationToken cancellationToken = default)
    {
        return await _context.InterviewEvaluations
            .AsNoTracking()
            .Where(x =>
                x.Interview.JobApplicationId == jobApplicationId &&
                x.Interview.Status == InterviewStatus.Completed)
            .OrderByDescending(x => x.EvaluatedOn)
            .ThenByDescending(x => x.Id)
            .Select(x =>
                (InterviewRecommendation?)x.Recommendation)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
