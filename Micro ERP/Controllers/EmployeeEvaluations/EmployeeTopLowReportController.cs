using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow;
using MicroERP.Application.Features.EmployeeEvaluations.Queries.TopLow;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeEvaluations;

[ApiController]
[Route("api/employee-evaluations/top-low")]
public class EmployeeTopLowReportController : ControllerBase
{
    // =========================================================
    // Manual composition: DependencyInjection.cs is shared and
    // must not be edited, so the Top/Low services are created
    // here from the already-registered dependencies.
    // =========================================================

    private readonly ITopLowReportQueries _queries;
    private readonly ITopLowExcelExportService _excelExportService;

    public EmployeeTopLowReportController(
        IApplicationDbContext context,
        IExcelExportService excelExportService)
    {
        _queries =
            new TopLowReportQueries(context);

        _excelExportService =
            new TopLowExcelExportService(
                _queries,
                excelExportService);
    }


    // =========================================================
    // Ranking List
    // =========================================================

    [HttpGet("ranking")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.View)]
    public async Task<ActionResult<Result<List<TopLowRankingItemDto>>>>
        GetRanking(
            [FromQuery] TopLowRankingFilterDto filter,
            CancellationToken ct)
    {
        var result =
            await _queries.GetRankingAsync(
                filter,
                ct);

        return Ok(result);
    }


    // =========================================================
    // Excel - Single (Top OR Low)
    // =========================================================

    [HttpGet("export/excel")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.Export)]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] TopLowRankingFilterDto filter,
        [FromQuery] string? Lang,
        CancellationToken ct)
    {
        var result =
            await _excelExportService.ExportAsync(
                filter,
                Lang,
                ct);

        if (!result.Success)
        {
            return BadRequest(
                result.Message);
        }

        if (result.Data == null ||
            result.Data.Length == 0)
        {
            return BadRequest(
                "Failed to generate top/low evaluation Excel file.");
        }

        var fileName =
            BuildSingleFileName(filter);

        return File(
            result.Data,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    // =========================================================
    // Excel - Combined (Top sheet + Low sheet)
    // =========================================================

    [HttpGet("export/excel/combined")]
    [Authorize(
        Policy = HRPermissions.EmployeeEvaluation.Export)]
    public async Task<IActionResult> ExportCombinedExcel(
        [FromQuery] TopLowCombinedExcelFilterDto filter,
        CancellationToken ct)
    {
        var result =
            await _excelExportService.ExportCombinedAsync(
                filter,
                ct);

        if (!result.Success)
        {
            return BadRequest(
                result.Message);
        }

        if (result.Data == null ||
            result.Data.Length == 0)
        {
            return BadRequest(
                "Failed to generate top/low evaluation Excel file.");
        }

        var fileName =
            BuildCombinedFileName(filter);

        return File(
            result.Data,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    // =========================================================
    // File Name Helpers
    // =========================================================

    private static string BuildSingleFileName(
        TopLowRankingFilterDto filter)
    {
        var prefix =
            filter.Type == EvaluationRankingType.Low
                ? "Low"
                : "Top";

        var periodLabel =
            BuildPeriodLabel(
                filter.Period,
                filter.Year,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        return
            $"{prefix}-Evaluations-{periodLabel}.xlsx";
    }

    private static string BuildCombinedFileName(
        TopLowCombinedExcelFilterDto filter)
    {
        var periodLabel =
            BuildPeriodLabel(
                filter.Period,
                filter.Year,
                filter.Month,
                filter.Quarter,
                filter.HalfYear);

        return
            $"Top-Low-Evaluations-{periodLabel}.xlsx";
    }

    private static string BuildPeriodLabel(
        EvaluationReportPeriod period,
        int year,
        int? month,
        int? quarter,
        int? halfYear)
    {
        return period switch
        {
            EvaluationReportPeriod.Monthly =>
                $"{year}-Monthly-{month ?? 1}",

            EvaluationReportPeriod.Quarterly =>
                $"{year}-Quarterly-Q{quarter ?? 1}",

            EvaluationReportPeriod.HalfYearly =>
                $"{year}-HalfYearly-{halfYear ?? 1}",

            EvaluationReportPeriod.Yearly =>
                year.ToString(),

            _ =>
                year.ToString()
        };
    }
}
