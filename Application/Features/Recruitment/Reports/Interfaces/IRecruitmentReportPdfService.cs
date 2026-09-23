using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;

namespace MicroERP.Application.Features.Recruitment.Reports.Interfaces;

public interface IRecruitmentReportPdfService
{
    Task<Result<byte[]>> GenerateVacancyReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> GenerateCandidateReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> GenerateApplicationPipelineReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> GenerateInterviewReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> GenerateOfferReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> GenerateHiringReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
