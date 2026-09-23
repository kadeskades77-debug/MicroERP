using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;
using MicroERP.Application.Features.Recruitment.Reports.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RecruitmentReportController : BaseApiController
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string PdfContentType = "application/pdf";

    private readonly IRecruitmentReportQueries _queries;
    private readonly IRecruitmentReportExcelExportService _excelExportService;
    private readonly IRecruitmentReportPdfService _pdfService;

    public RecruitmentReportController(
        IRecruitmentReportQueries queries,
        IRecruitmentReportExcelExportService excelExportService,
        IRecruitmentReportPdfService pdfService)
    {
        _queries = queries;
        _excelExportService = excelExportService;
        _pdfService = pdfService;
    }

    // =========================================================
    // Report Endpoints (View)
    // =========================================================

    [HttpGet("vacancies")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetVacancies(
        [FromQuery] RecruitmentReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetVacancyReportPagedAsync(
                filter,
                request,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("candidates")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetCandidates(
        [FromQuery] RecruitmentReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetCandidateReportPagedAsync(
                filter,
                request,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("applications")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetApplications(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetApplicationPipelineReportAsync(
                filter,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("interviews")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetInterviews(
        [FromQuery] RecruitmentReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetInterviewReportPagedAsync(
                filter,
                request,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("offers")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetOffers(
        [FromQuery] RecruitmentReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetOfferReportPagedAsync(
                filter,
                request,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("hiring")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetHiring(
        [FromQuery] RecruitmentReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetHiringReportPagedAsync(
                filter,
                request,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("summary")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetRecruitmentSummaryAsync(
                filter,
                cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("dashboard")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.View)]
    public async Task<IActionResult> GetDashboard(
        CancellationToken cancellationToken = default)
    {
        var result =
            await _queries.GetRecruitmentDashboardAsync(
                cancellationToken);

        return HandleResult(result);
    }

    // =========================================================
    // Excel Export Endpoints (Export)
    // =========================================================

    [HttpGet("vacancies/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportVacancies(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportVacancyReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"VacancyReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpGet("candidates/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportCandidates(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportCandidateReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"CandidateReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpGet("applications/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportApplications(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportApplicationPipelineReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"ApplicationPipelineReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpGet("interviews/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportInterviews(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportInterviewReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"InterviewReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpGet("offers/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportOffers(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportOfferReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"OfferReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpGet("hiring/export")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportHiring(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _excelExportService.ExportHiringReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            ExcelContentType,
            $"HiringReport_{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    // =========================================================
    // PDF Export Endpoints (Export)
    // =========================================================

    [HttpGet("vacancies/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportVacanciesPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateVacancyReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"VacancyReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("candidates/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportCandidatesPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateCandidateReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"CandidateReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("applications/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportApplicationsPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateApplicationPipelineReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"ApplicationPipelineReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("interviews/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportInterviewsPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateInterviewReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"InterviewReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("offers/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportOffersPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateOfferReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"OfferReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }

    [HttpGet("hiring/pdf")]
    [Authorize(
        Policy = RecruitmentPermissions.RecruitmentReport.Export)]
    public async Task<IActionResult> ExportHiringPdf(
        [FromQuery] RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _pdfService.GenerateHiringReportPdfAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return File(
            result.Data!,
            PdfContentType,
            $"HiringReport_{DateTime.UtcNow:yyyyMMdd}.pdf");
    }
}
