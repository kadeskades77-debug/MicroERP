using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;
using MicroERP.Application.Features.Recruitment.Reports.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.Queries;

public class RecruitmentReportQueries : IRecruitmentReportQueries
{
    private readonly IApplicationDbContext _context;

    public RecruitmentReportQueries(IApplicationDbContext context)
    {
        _context = context;
    }

    // =========================================================
    // Vacancy Report
    // =========================================================

    public async Task<Result<List<VacancyReportDto>>> GetVacancyReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<List<VacancyReportDto>>.Failure(error);

        var items =
            await ProjectVacancies(BuildVacancyQuery(filter))
                .OrderBy(x => x.Code)
                .ThenBy(x => x.VacancyId)
                .ToListAsync(cancellationToken);

        return Result<List<VacancyReportDto>>.Succeeded(items);
    }

    public async Task<Result<PagedResult<VacancyReportDto>>> GetVacancyReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<PagedResult<VacancyReportDto>>.Failure(error);

        var query = ProjectVacancies(BuildVacancyQuery(filter));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(x =>
                x.Code.ToLower().Contains(term) ||
                x.Title.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var (pageNumber, pageSize) = NormalizePaging(request);

        var items =
            await SortVacancies(query, request)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return Result<PagedResult<VacancyReportDto>>.Succeeded(
            new PagedResult<VacancyReportDto>(
                items, totalCount, pageNumber, pageSize));
    }

    private IQueryable<JobVacancy> BuildVacancyQuery(
        RecruitmentReportFilterDto filter)
    {
        var query =
            _context.JobVacancies
                .AsNoTracking()
                .AsQueryable();

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x => x.CreatedOn < toExclusive.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x =>
                x.DepartmentId == filter.DepartmentId.Value);

        if (filter.PositionId.HasValue)
            query = query.Where(x =>
                x.PositionId == filter.PositionId.Value);

        if (filter.RecruiterEmployeeId.HasValue)
            query = query.Where(x =>
                x.RecruiterEmployeeId == filter.RecruiterEmployeeId.Value);

        if (filter.HiringManagerEmployeeId.HasValue)
            query = query.Where(x =>
                x.HiringManagerEmployeeId == filter.HiringManagerEmployeeId.Value);

        return query;
    }

    private static IQueryable<VacancyReportDto> ProjectVacancies(
        IQueryable<JobVacancy> query)
    {
        return query.Select(x => new VacancyReportDto
        {
            VacancyId = x.Id,
            Code = x.Code,
            Title = x.TitleEn,
            Department = x.Department.NameEn,
            Position = x.Position.NameEn,
            EmploymentType = x.EmploymentType,
            NumberOfOpenings = x.NumberOfOpenings,
            Status = x.Status,
            PublishedOn = x.PublishedOn,
            ClosedOn = x.ClosedOn,
            ExpiresOn = x.ExpiresOn,
            HiringManager =
                x.HiringManagerEmployee != null
                    ? x.HiringManagerEmployee.User.FullName
                    : null,
            Recruiter =
                x.RecruiterEmployee != null
                    ? x.RecruiterEmployee.User.FullName
                    : null,
            ApplicationCount = x.JobApplications.Count,
            InterviewingCount = x.JobApplications.Count(a =>
                a.Status == ApplicationStatus.Interviewing),
            OfferCount = x.JobApplications.Count(a =>
                a.Status == ApplicationStatus.Offer),
            HiredCount = x.JobApplications.Count(a =>
                a.Status == ApplicationStatus.Hired)
        });
    }

    private static IQueryable<VacancyReportDto> SortVacancies(
        IQueryable<VacancyReportDto> query,
        PagedRequest request)
    {
        var key = request.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<VacancyReportDto> ordered = key switch
        {
            "title" => request.Descending
                ? query.OrderByDescending(x => x.Title)
                : query.OrderBy(x => x.Title),
            "status" => request.Descending
                ? query.OrderByDescending(x => x.Status)
                : query.OrderBy(x => x.Status),
            "published" => request.Descending
                ? query.OrderByDescending(x => x.PublishedOn)
                : query.OrderBy(x => x.PublishedOn),
            _ => request.Descending
                ? query.OrderByDescending(x => x.Code)
                : query.OrderBy(x => x.Code)
        };

        return ordered.ThenBy(x => x.VacancyId);
    }

    // =========================================================
    // Candidate Report
    // =========================================================

    public async Task<Result<List<CandidateReportDto>>> GetCandidateReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<List<CandidateReportDto>>.Failure(error);

        var items =
            await ProjectCandidates(BuildCandidateQuery(filter))
                .OrderBy(x => x.FullName)
                .ThenBy(x => x.CandidateId)
                .ToListAsync(cancellationToken);

        return Result<List<CandidateReportDto>>.Succeeded(items);
    }

    public async Task<Result<PagedResult<CandidateReportDto>>> GetCandidateReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<PagedResult<CandidateReportDto>>.Failure(error);

        var query = ProjectCandidates(BuildCandidateQuery(filter));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(x =>
                x.FullName.ToLower().Contains(term) ||
                (x.Email != null && x.Email.ToLower().Contains(term)) ||
                (x.Phone != null && x.Phone.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var (pageNumber, pageSize) = NormalizePaging(request);

        var items =
            await SortCandidates(query, request)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return Result<PagedResult<CandidateReportDto>>.Succeeded(
            new PagedResult<CandidateReportDto>(
                items, totalCount, pageNumber, pageSize));
    }

    private IQueryable<Candidate> BuildCandidateQuery(
        RecruitmentReportFilterDto filter)
    {
        var query =
            _context.Candidates
                .AsNoTracking()
                .AsQueryable();

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x => x.CreatedOn < toExclusive.Value);

        if (filter.CandidateSource.HasValue)
            query = query.Where(x =>
                x.Source == filter.CandidateSource.Value);

        if (filter.CandidateId.HasValue)
            query = query.Where(x =>
                x.Id == filter.CandidateId.Value);

        return query;
    }

    private static IQueryable<CandidateReportDto> ProjectCandidates(
        IQueryable<Candidate> query)
    {
        return query.Select(x => new CandidateReportDto
        {
            CandidateId = x.Id,
            FullName = x.FullName,
            Email = x.Email,
            Phone = x.Phone,
            Source = x.Source,
            CurrentTitle = x.CurrentTitle,
            YearsOfExperience = x.YearsOfExperience,
            ExpectedSalary = x.ExpectedSalary,
            ApplicationCount = x.JobApplications.Count,
            ActiveApplicationCount = x.JobApplications.Count(a =>
                a.Status != ApplicationStatus.Hired &&
                a.Status != ApplicationStatus.Rejected &&
                a.Status != ApplicationStatus.Withdrawn &&
                a.Status != ApplicationStatus.Cancelled),
            HiredApplicationCount = x.JobApplications.Count(a =>
                a.Status == ApplicationStatus.Hired),
            RejectedApplicationCount = x.JobApplications.Count(a =>
                a.Status == ApplicationStatus.Rejected),
            LatestApplicationStatus =
                x.JobApplications
                    .OrderByDescending(a => a.AppliedOn)
                    .ThenByDescending(a => a.Id)
                    .Select(a => (ApplicationStatus?)a.Status)
                    .FirstOrDefault(),
            CreatedOn = x.CreatedOn
        });
    }

    private static IQueryable<CandidateReportDto> SortCandidates(
        IQueryable<CandidateReportDto> query,
        PagedRequest request)
    {
        var key = request.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<CandidateReportDto> ordered = key switch
        {
            "source" => request.Descending
                ? query.OrderByDescending(x => x.Source)
                : query.OrderBy(x => x.Source),
            "created" => request.Descending
                ? query.OrderByDescending(x => x.CreatedOn)
                : query.OrderBy(x => x.CreatedOn),
            "experience" => request.Descending
                ? query.OrderByDescending(x => x.YearsOfExperience)
                : query.OrderBy(x => x.YearsOfExperience),
            _ => request.Descending
                ? query.OrderByDescending(x => x.FullName)
                : query.OrderBy(x => x.FullName)
        };

        return ordered.ThenBy(x => x.CandidateId);
    }

    // =========================================================
    // Application Pipeline Report
    // =========================================================

    public async Task<Result<ApplicationPipelineReportDto>> GetApplicationPipelineReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<ApplicationPipelineReportDto>.Failure(error);

        var query =
            _context.JobApplications
                .AsNoTracking()
                .AsQueryable();

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x => x.AppliedOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x => x.AppliedOn < toExclusive.Value);

        if (filter.VacancyId.HasValue)
            query = query.Where(x =>
                x.JobVacancyId == filter.VacancyId.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.DepartmentId == filter.DepartmentId.Value);

        if (filter.PositionId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.PositionId == filter.PositionId.Value);

        if (filter.RecruiterEmployeeId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.RecruiterEmployeeId ==
                filter.RecruiterEmployeeId.Value);

        if (filter.HiringManagerEmployeeId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.HiringManagerEmployeeId ==
                filter.HiringManagerEmployeeId.Value);

        if (filter.CandidateSource.HasValue)
            query = query.Where(x =>
                x.Candidate.Source == filter.CandidateSource.Value);

        if (filter.ApplicationStatus.HasValue)
            query = query.Where(x =>
                x.Status == filter.ApplicationStatus.Value);

        var counts =
            await query
                .GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

        var map = counts.ToDictionary(
            g => g.Status,
            g => g.Count);

        var report = new ApplicationPipelineReportDto
        {
            Submitted = GetValueOrDefault(map, ApplicationStatus.Submitted),
            Screening = GetValueOrDefault(map, ApplicationStatus.Screening),
            Interviewing = GetValueOrDefault(map, ApplicationStatus.Interviewing),
            Offer = GetValueOrDefault(map, ApplicationStatus.Offer),
            Hired = GetValueOrDefault(map, ApplicationStatus.Hired),
            Rejected = GetValueOrDefault(map, ApplicationStatus.Rejected),
            Withdrawn = GetValueOrDefault(map, ApplicationStatus.Withdrawn),
            Cancelled = GetValueOrDefault(map, ApplicationStatus.Cancelled)
        };

        report.Total = counts.Sum(g => g.Count);

        return Result<ApplicationPipelineReportDto>.Succeeded(report);
    }

    // =========================================================
    // Interview Report
    // =========================================================

    public async Task<Result<List<InterviewReportDto>>> GetInterviewReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<List<InterviewReportDto>>.Failure(error);

        var items =
            await ProjectInterviews(BuildInterviewQuery(filter))
                .OrderBy(x => x.ScheduledOn)
                .ThenBy(x => x.InterviewId)
                .ToListAsync(cancellationToken);

        return Result<List<InterviewReportDto>>.Succeeded(items);
    }

    public async Task<Result<PagedResult<InterviewReportDto>>> GetInterviewReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<PagedResult<InterviewReportDto>>.Failure(error);

        var query = ProjectInterviews(BuildInterviewQuery(filter));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(x =>
                x.CandidateName.ToLower().Contains(term) ||
                (x.VacancyTitle != null &&
                 x.VacancyTitle.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var (pageNumber, pageSize) = NormalizePaging(request);

        var items =
            await SortInterviews(query, request)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return Result<PagedResult<InterviewReportDto>>.Succeeded(
            new PagedResult<InterviewReportDto>(
                items, totalCount, pageNumber, pageSize));
    }

    private IQueryable<Interview> BuildInterviewQuery(
        RecruitmentReportFilterDto filter)
    {
        var query =
            _context.Interviews
                .AsNoTracking()
                .AsQueryable();

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x => x.ScheduledOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x => x.ScheduledOn < toExclusive.Value);

        if (filter.InterviewStatus.HasValue)
            query = query.Where(x =>
                x.Status == filter.InterviewStatus.Value);

        if (filter.VacancyId.HasValue)
            query = query.Where(x =>
                x.JobApplication.JobVacancyId == filter.VacancyId.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x =>
                x.JobApplication.JobVacancy.DepartmentId ==
                filter.DepartmentId.Value);

        if (filter.CandidateId.HasValue)
            query = query.Where(x =>
                x.JobApplication.CandidateId == filter.CandidateId.Value);

        return query;
    }

    private static IQueryable<InterviewReportDto> ProjectInterviews(
        IQueryable<Interview> query)
    {
        return query.Select(x => new InterviewReportDto
        {
            InterviewId = x.Id,
            CandidateName = x.JobApplication.Candidate.FullName,
            VacancyTitle = x.JobApplication.JobVacancy.TitleEn,
            InterviewType = x.InterviewType,
            InterviewerName =
                x.InterviewerEmployee != null
                    ? x.InterviewerEmployee.User.FullName
                    : null,
            ScheduledOn = x.ScheduledOn,
            DurationMinutes = x.DurationMinutes,
            Status = x.Status,
            RoundNumber = x.RoundNumber,
            CompletedOn = x.CompletedOn,
            HasEvaluation = x.InterviewEvaluation != null,
            Recommendation =
                x.InterviewEvaluation == null
                    ? (InterviewRecommendation?)null
                    : x.InterviewEvaluation.Recommendation
        });
    }

    private static IQueryable<InterviewReportDto> SortInterviews(
        IQueryable<InterviewReportDto> query,
        PagedRequest request)
    {
        var key = request.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<InterviewReportDto> ordered = key switch
        {
            "status" => request.Descending
                ? query.OrderByDescending(x => x.Status)
                : query.OrderBy(x => x.Status),
            "candidate" => request.Descending
                ? query.OrderByDescending(x => x.CandidateName)
                : query.OrderBy(x => x.CandidateName),
            "round" => request.Descending
                ? query.OrderByDescending(x => x.RoundNumber)
                : query.OrderBy(x => x.RoundNumber),
            _ => request.Descending
                ? query.OrderByDescending(x => x.ScheduledOn)
                : query.OrderBy(x => x.ScheduledOn)
        };

        return ordered.ThenBy(x => x.InterviewId);
    }

    // =========================================================
    // Offer Report
    // =========================================================

    public async Task<Result<List<OfferReportDto>>> GetOfferReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<List<OfferReportDto>>.Failure(error);

        var items =
            await ProjectOffers(BuildOfferQuery(filter))
                .OrderBy(x => x.OfferId)
                .ToListAsync(cancellationToken);

        return Result<List<OfferReportDto>>.Succeeded(items);
    }

    public async Task<Result<PagedResult<OfferReportDto>>> GetOfferReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<PagedResult<OfferReportDto>>.Failure(error);

        var query = ProjectOffers(BuildOfferQuery(filter));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(x =>
                x.CandidateName.ToLower().Contains(term) ||
                (x.VacancyTitle != null &&
                 x.VacancyTitle.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var (pageNumber, pageSize) = NormalizePaging(request);

        var items =
            await SortOffers(query, request)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return Result<PagedResult<OfferReportDto>>.Succeeded(
            new PagedResult<OfferReportDto>(
                items, totalCount, pageNumber, pageSize));
    }

    private IQueryable<JobOffer> BuildOfferQuery(
        RecruitmentReportFilterDto filter)
    {
        var query =
            _context.JobOffers
                .AsNoTracking()
                .AsQueryable();

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x => x.CreatedOn < toExclusive.Value);

        if (filter.OfferStatus.HasValue)
            query = query.Where(x =>
                x.Status == filter.OfferStatus.Value);

        if (filter.VacancyId.HasValue)
            query = query.Where(x =>
                x.JobApplication.JobVacancyId == filter.VacancyId.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x =>
                x.JobApplication.JobVacancy.DepartmentId ==
                filter.DepartmentId.Value);

        if (filter.CandidateId.HasValue)
            query = query.Where(x =>
                x.JobApplication.CandidateId == filter.CandidateId.Value);

        return query;
    }

    private static IQueryable<OfferReportDto> ProjectOffers(
        IQueryable<JobOffer> query)
    {
        return query.Select(x => new OfferReportDto
        {
            OfferId = x.Id,
            CandidateName = x.JobApplication.Candidate.FullName,
            VacancyTitle = x.JobApplication.JobVacancy.TitleEn,
            JobApplicationId = x.JobApplicationId,
            Salary = x.Salary,
            StartDate = x.StartDate,
            ExpiryDate = x.ExpiryDate,
            Status = x.Status,
            SentOn = x.SentOn,
            DecisionDate = x.DecidedOn,
            DecisionNotes = x.DecisionNotes
        });
    }

    private static IQueryable<OfferReportDto> SortOffers(
        IQueryable<OfferReportDto> query,
        PagedRequest request)
    {
        var key = request.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<OfferReportDto> ordered = key switch
        {
            "status" => request.Descending
                ? query.OrderByDescending(x => x.Status)
                : query.OrderBy(x => x.Status),
            "salary" => request.Descending
                ? query.OrderByDescending(x => x.Salary)
                : query.OrderBy(x => x.Salary),
            "sent" => request.Descending
                ? query.OrderByDescending(x => x.SentOn)
                : query.OrderBy(x => x.SentOn),
            _ => request.Descending
                ? query.OrderByDescending(x => x.OfferId)
                : query.OrderBy(x => x.OfferId)
        };

        return ordered.ThenBy(x => x.OfferId);
    }

    // =========================================================
    // Hiring Report
    // =========================================================

    public async Task<Result<List<HiringReportDto>>> GetHiringReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<List<HiringReportDto>>.Failure(error);

        var items =
            await ProjectHires(BuildHiringQuery(filter))
                .OrderBy(x => x.HireDate)
                .ThenBy(x => x.JobApplicationId)
                .ToListAsync(cancellationToken);

        return Result<List<HiringReportDto>>.Succeeded(items);
    }

    public async Task<Result<PagedResult<HiringReportDto>>> GetHiringReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<PagedResult<HiringReportDto>>.Failure(error);

        var query = ProjectHires(BuildHiringQuery(filter));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(x =>
                x.CandidateName.ToLower().Contains(term) ||
                (x.VacancyTitle != null &&
                 x.VacancyTitle.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var (pageNumber, pageSize) = NormalizePaging(request);

        var items =
            await SortHires(query, request)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return Result<PagedResult<HiringReportDto>>.Succeeded(
            new PagedResult<HiringReportDto>(
                items, totalCount, pageNumber, pageSize));
    }

    private IQueryable<JobApplication> BuildHiringQuery(
        RecruitmentReportFilterDto filter)
    {
        var query =
            _context.JobApplications
                .AsNoTracking()
                .Where(x =>
                    x.HiredEmployeeId != null ||
                    x.Status == ApplicationStatus.Hired);

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        if (from.HasValue)
            query = query.Where(x =>
                x.HiredOn != null && x.HiredOn >= from.Value);

        if (toExclusive.HasValue)
            query = query.Where(x =>
                x.HiredOn != null && x.HiredOn < toExclusive.Value);

        if (filter.VacancyId.HasValue)
            query = query.Where(x =>
                x.JobVacancyId == filter.VacancyId.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.DepartmentId == filter.DepartmentId.Value);

        if (filter.PositionId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.PositionId == filter.PositionId.Value);

        if (filter.RecruiterEmployeeId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.RecruiterEmployeeId ==
                filter.RecruiterEmployeeId.Value);

        if (filter.HiringManagerEmployeeId.HasValue)
            query = query.Where(x =>
                x.JobVacancy.HiringManagerEmployeeId ==
                filter.HiringManagerEmployeeId.Value);

        if (filter.CandidateId.HasValue)
            query = query.Where(x =>
                x.CandidateId == filter.CandidateId.Value);

        return query;
    }

    private static IQueryable<HiringReportDto> ProjectHires(
        IQueryable<JobApplication> query)
    {
        return query.Select(x => new HiringReportDto
        {
            CandidateName = x.Candidate.FullName,
            VacancyTitle = x.JobVacancy.TitleEn,
            DepartmentName = x.JobVacancy.Department.NameEn,
            PositionName = x.JobVacancy.Position.NameEn,
            EmployeeId = x.HiredEmployeeId,
            HireDate =
                x.HiredOn ??
                (DateTime?)x.HiredEmployee!.HireDate,
            HireSalary =
                x.HireSalary ??
                (decimal?)x.HiredEmployee!.Salary,
            JobApplicationId = x.Id,
            OfferId =
                x.JobOffers
                    .Where(o => o.Status == OfferStatus.Accepted)
                    .OrderByDescending(o => o.Id)
                    .Select(o => (int?)o.Id)
                    .FirstOrDefault(),
            RecruiterName =
                x.JobVacancy.RecruiterEmployee != null
                    ? x.JobVacancy.RecruiterEmployee.User.FullName
                    : null,
            HiringManagerName =
                x.JobVacancy.HiringManagerEmployee != null
                    ? x.JobVacancy.HiringManagerEmployee.User.FullName
                    : null
        });
    }

    private static IQueryable<HiringReportDto> SortHires(
        IQueryable<HiringReportDto> query,
        PagedRequest request)
    {
        var key = request.SortBy?.Trim().ToLowerInvariant();

        IOrderedQueryable<HiringReportDto> ordered = key switch
        {
            "salary" => request.Descending
                ? query.OrderByDescending(x => x.HireSalary)
                : query.OrderBy(x => x.HireSalary),
            "candidate" => request.Descending
                ? query.OrderByDescending(x => x.CandidateName)
                : query.OrderBy(x => x.CandidateName),
            _ => request.Descending
                ? query.OrderByDescending(x => x.HireDate)
                : query.OrderBy(x => x.HireDate)
        };

        return ordered.ThenBy(x => x.JobApplicationId);
    }

    // =========================================================
    // Recruitment Summary
    // =========================================================

    public async Task<Result<RecruitmentSummaryDto>> GetRecruitmentSummaryAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateDateRange(filter);
        if (error != null)
            return Result<RecruitmentSummaryDto>.Failure(error);

        var from = GetDateFromBound(filter);
        var toExclusive = GetDateToExclusiveBound(filter);

        var vacancyQuery =
            _context.JobVacancies
                .AsNoTracking()
                .AsQueryable();

        if (from.HasValue)
            vacancyQuery = vacancyQuery.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            vacancyQuery = vacancyQuery.Where(x => x.CreatedOn < toExclusive.Value);

        var candidateQuery =
            _context.Candidates
                .AsNoTracking()
                .AsQueryable();

        if (from.HasValue)
            candidateQuery = candidateQuery.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            candidateQuery = candidateQuery.Where(x => x.CreatedOn < toExclusive.Value);

        var applicationQuery =
            _context.JobApplications
                .AsNoTracking()
                .AsQueryable();

        if (from.HasValue)
            applicationQuery = applicationQuery.Where(x => x.AppliedOn >= from.Value);

        if (toExclusive.HasValue)
            applicationQuery = applicationQuery.Where(x => x.AppliedOn < toExclusive.Value);

        var interviewQuery =
            _context.Interviews
                .AsNoTracking()
                .AsQueryable();

        if (from.HasValue)
            interviewQuery = interviewQuery.Where(x => x.ScheduledOn >= from.Value);

        if (toExclusive.HasValue)
            interviewQuery = interviewQuery.Where(x => x.ScheduledOn < toExclusive.Value);

        var offerQuery =
            _context.JobOffers
                .AsNoTracking()
                .AsQueryable();

        if (from.HasValue)
            offerQuery = offerQuery.Where(x => x.CreatedOn >= from.Value);

        if (toExclusive.HasValue)
            offerQuery = offerQuery.Where(x => x.CreatedOn < toExclusive.Value);

        var hireQuery =
            _context.JobApplications
                .AsNoTracking()
                .Where(x => x.Status == ApplicationStatus.Hired);

        if (from.HasValue)
            hireQuery = hireQuery.Where(x =>
                x.HiredOn != null && x.HiredOn >= from.Value);

        if (toExclusive.HasValue)
            hireQuery = hireQuery.Where(x =>
                x.HiredOn != null && x.HiredOn < toExclusive.Value);

        var vacancyCounts =
            await vacancyQuery
                .GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

        var applicationCounts =
            await applicationQuery
                .GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

        var interviewCounts =
            await interviewQuery
                .GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

        var offerCounts =
            await offerQuery
                .GroupBy(x => x.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

        var totalCandidates =
            await candidateQuery.CountAsync(cancellationToken);

        var totalHires =
            await hireQuery.CountAsync(cancellationToken);

        var vacancyMap = vacancyCounts.ToDictionary(
            g => g.Status, g => g.Count);

        var applicationMap = applicationCounts.ToDictionary(
            g => g.Status, g => g.Count);

        var interviewMap = interviewCounts.ToDictionary(
            g => g.Status, g => g.Count);

        var offerMap = offerCounts.ToDictionary(
            g => g.Status, g => g.Count);

        var summary = new RecruitmentSummaryDto
        {
            TotalVacancies = vacancyCounts.Sum(g => g.Count),
            PublishedVacancies =
                GetValueOrDefault(vacancyMap, VacancyStatus.Published),
            ClosedVacancies =
                GetValueOrDefault(vacancyMap, VacancyStatus.Closed),
            TotalCandidates = totalCandidates,
            TotalApplications = applicationCounts.Sum(g => g.Count),
            SubmittedApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Submitted),
            ScreeningApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Screening),
            InterviewingApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Interviewing),
            OfferApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Offer),
            HiredApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Hired),
            RejectedApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Rejected),
            WithdrawnApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Withdrawn),
            CancelledApplications =
                GetValueOrDefault(applicationMap, ApplicationStatus.Cancelled),
            TotalInterviews = interviewCounts.Sum(g => g.Count),
            CompletedInterviews =
                GetValueOrDefault(interviewMap, InterviewStatus.Completed),
            CancelledInterviews =
                GetValueOrDefault(interviewMap, InterviewStatus.Cancelled),
            NoShowInterviews =
                GetValueOrDefault(interviewMap, InterviewStatus.NoShow),
            TotalOffers = offerCounts.Sum(g => g.Count),
            SentOffers =
                GetValueOrDefault(offerMap, OfferStatus.Sent),
            AcceptedOffers =
                GetValueOrDefault(offerMap, OfferStatus.Accepted),
            RejectedOffers =
                GetValueOrDefault(offerMap, OfferStatus.Rejected),
            WithdrawnOffers =
                GetValueOrDefault(offerMap, OfferStatus.Withdrawn),
            ExpiredOffers =
                GetValueOrDefault(offerMap, OfferStatus.Expired),
            TotalHires = totalHires
        };

        return Result<RecruitmentSummaryDto>.Succeeded(summary);
    }

    // =========================================================
    // Recruitment Dashboard / KPI
    // =========================================================

    public async Task<Result<RecruitmentDashboardDto>> GetRecruitmentDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var openVacancies =
            await _context.JobVacancies
                .AsNoTracking()
                .CountAsync(x =>
                    x.Status == VacancyStatus.Published,
                    cancellationToken);

        var totalCandidates =
            await _context.Candidates
                .AsNoTracking()
                .CountAsync(cancellationToken);

        var totalApplications =
            await _context.JobApplications
                .AsNoTracking()
                .CountAsync(cancellationToken);

        var totalInterviews =
            await _context.Interviews
                .AsNoTracking()
                .CountAsync(cancellationToken);

        var pendingOffers =
            await _context.JobOffers
                .AsNoTracking()
                .CountAsync(x =>
                    x.Status == OfferStatus.Draft ||
                    x.Status == OfferStatus.Sent,
                    cancellationToken);

        var totalHires =
            await _context.JobApplications
                .AsNoTracking()
                .CountAsync(x =>
                    x.Status == ApplicationStatus.Hired,
                    cancellationToken);

        var hireDurations =
            await _context.JobApplications
                .AsNoTracking()
                .Where(x =>
                    x.Status == ApplicationStatus.Hired &&
                    x.HiredOn != null)
                .Select(x => new
                {
                    x.AppliedOn,
                    x.HiredOn
                })
                .ToListAsync(cancellationToken);

        double? averageTimeToHireDays =
            hireDurations.Count == 0
                ? null
                : Math.Round(
                    hireDurations.Average(x =>
                        (x.HiredOn!.Value - x.AppliedOn).TotalDays),
                    1);

        var conversionRate =
            totalApplications == 0
                ? 0
                : Math.Round(
                    (double)totalHires * 100 / totalApplications,
                    2);

        var dashboard = new RecruitmentDashboardDto
        {
            OpenVacancies = openVacancies,
            TotalCandidates = totalCandidates,
            TotalApplications = totalApplications,
            TotalInterviews = totalInterviews,
            PendingOffers = pendingOffers,
            TotalHires = totalHires,
            AverageTimeToHireDays = averageTimeToHireDays,
            ApplicationToHireConversionRate = conversionRate
        };

        return Result<RecruitmentDashboardDto>.Succeeded(dashboard);
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static string? ValidateDateRange(
        RecruitmentReportFilterDto filter)
    {
        if (filter.DateFrom.HasValue &&
            filter.DateTo.HasValue &&
            filter.DateFrom.Value > filter.DateTo.Value)
        {
            return "DateFrom must be less than or equal to DateTo.";
        }

        return null;
    }

    private static DateTime? GetDateFromBound(
        RecruitmentReportFilterDto filter)
    {
        return filter.DateFrom?.ToDateTime(TimeOnly.MinValue);
    }

    private static DateTime? GetDateToExclusiveBound(
        RecruitmentReportFilterDto filter)
    {
        return filter.DateTo?
            .ToDateTime(TimeOnly.MinValue)
            .AddDays(1);
    }

    private static (int PageNumber, int PageSize) NormalizePaging(
        PagedRequest request)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        return (pageNumber, pageSize);
    }

    private static int GetValueOrDefault<T>(
        Dictionary<T, int> map,
        T key)
        where T : struct, Enum
    {
        return map.TryGetValue(key, out var value) ? value : 0;
    }
}
