using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Queries;

public class PublicJobApplicationQueries : IPublicJobApplicationQueries
{
    private readonly IApplicationDbContext _context;

    public PublicJobApplicationQueries(IApplicationDbContext context)
    {
        _context = context;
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

    public async Task<bool> EmailExistsOnCandidateAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default)
    {
        return await _context.Candidates
            .IgnoreQueryFilters()
            .AnyAsync(
                x =>
                    x.Email != null &&
                    x.Email.ToLower() == normalizedEmail,
                cancellationToken);
    }

    public async Task<bool> ApplicationExistsByEmailForVacancyAsync(
        int jobVacancyId,
        string normalizedEmail,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .IgnoreQueryFilters()
            .AnyAsync(
                x =>
                    x.JobVacancyId == jobVacancyId &&
                    x.Candidate.Email != null &&
                    x.Candidate.Email.ToLower() == normalizedEmail,
                cancellationToken);
    }
}
