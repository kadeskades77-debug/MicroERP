using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;

namespace MicroERP.Application.Features.Recruitment.Reports.Interfaces;

public interface IRecruitmentReportQueries
{
    Task<Result<List<VacancyReportDto>>> GetVacancyReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<VacancyReportDto>>> GetVacancyReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<List<CandidateReportDto>>> GetCandidateReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<CandidateReportDto>>> GetCandidateReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ApplicationPipelineReportDto>> GetApplicationPipelineReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<List<InterviewReportDto>>> GetInterviewReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<InterviewReportDto>>> GetInterviewReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<List<OfferReportDto>>> GetOfferReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<OfferReportDto>>> GetOfferReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<List<HiringReportDto>>> GetHiringReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<HiringReportDto>>> GetHiringReportPagedAsync(
        RecruitmentReportFilterDto filter,
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<RecruitmentSummaryDto>> GetRecruitmentSummaryAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<RecruitmentDashboardDto>> GetRecruitmentDashboardAsync(
        CancellationToken cancellationToken = default);
}
