using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;

namespace MicroERP.Application.Features.Recruitment.Reports.Interfaces;

public interface IRecruitmentReportExcelExportService
{
    Task<Result<byte[]>> ExportVacancyReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportCandidateReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportApplicationPipelineReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportInterviewReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportOfferReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);

    Task<Result<byte[]>> ExportHiringReportAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default);
}
