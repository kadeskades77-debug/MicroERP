using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Interviews.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Interviews.Queries;

public class InterviewQueries : IInterviewQueries
{
    private readonly IApplicationDbContext _context;

    public InterviewQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Interview?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Interviews
            .Include(x => x.JobApplication)
                .ThenInclude(x => x.Candidate)
            .Include(x => x.JobApplication)
                .ThenInclude(x => x.JobVacancy)
            .Include(x => x.InterviewerEmployee)
                .ThenInclude(x => x.User)
            .Include(x => x.InterviewEvaluation)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<PagedResult<Interview>> GetPagedAsync(
        string? search,
        int? jobApplicationId,
        int? interviewerEmployeeId,
        InterviewStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query =
            _context.Interviews
                .AsNoTracking()
                .Include(x => x.JobApplication)
                    .ThenInclude(x => x.Candidate)
                .Include(x => x.InterviewerEmployee)
                    .ThenInclude(x => x.User)
                .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();

            query = query.Where(x =>
                (x.Location != null &&
                 x.Location.ToLower().Contains(term)) ||
                (x.Notes != null &&
                 x.Notes.ToLower().Contains(term)) ||
                (x.MeetingLink != null &&
                 x.MeetingLink.ToLower().Contains(term)) ||
                x.JobApplication.Candidate.FullName
                    .ToLower()
                    .Contains(term));
        }

        if (jobApplicationId.HasValue)
        {
            query = query.Where(x =>
                x.JobApplicationId == jobApplicationId.Value);
        }

        if (interviewerEmployeeId.HasValue)
        {
            query = query.Where(x =>
                x.InterviewerEmployeeId ==
                interviewerEmployeeId.Value);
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
                .OrderByDescending(x => x.ScheduledOn)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<Interview>(
            items,
            totalCount,
            pageNumber,
            pageSize);
    }

    public async Task<JobApplication?> GetApplicationByIdAsync(
        int jobApplicationId,
        CancellationToken cancellationToken = default)
    {
        return await _context.JobApplications
            .Include(x => x.Candidate)
            .Include(x => x.JobVacancy)
            .FirstOrDefaultAsync(
                x => x.Id == jobApplicationId,
                cancellationToken);
    }

    public async Task<bool> IsActiveEmployeeAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Employees
            .AnyAsync(
                x => x.Id == employeeId &&
                     x.Status == EmployeeStatus.Active,
                cancellationToken);
    }

    public async Task<bool> EvaluationExistsAsync(
        int interviewId,
        CancellationToken cancellationToken = default)
    {
        return await _context.InterviewEvaluations
            .IgnoreQueryFilters()
            .AnyAsync(
                x => x.InterviewId == interviewId,
                cancellationToken);
    }

    public async Task<InterviewEvaluation?> GetEvaluationByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.InterviewEvaluations
            .Include(x => x.Interview)
                .ThenInclude(x => x.JobApplication)
                    .ThenInclude(x => x.JobVacancy)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<InterviewEvaluation?> GetEvaluationByInterviewIdAsync(
        int interviewId,
        CancellationToken cancellationToken = default)
    {
        return await _context.InterviewEvaluations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.InterviewId == interviewId,
                cancellationToken);
    }
}
