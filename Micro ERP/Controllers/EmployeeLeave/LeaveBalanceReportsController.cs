using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;


[Route("api/leave-balance-reports")]
[ApiController]
[Authorize(Policy = HRPermissions.EmployeeLeave.View)]
public class LeaveBalanceReportsController
    : ControllerBase
{
    private readonly ILeaveBalanceReportQueries _queries;
    private readonly ILeaveBalanceExcelExportService _excelExportService;
    private readonly ILeaveBalancePdfService _pdfService;


    public LeaveBalanceReportsController(
        ILeaveBalanceReportQueries queries,
        ILeaveBalanceExcelExportService excelExportService,
        ILeaveBalancePdfService pdfService)
    {
        _queries = queries;
        _excelExportService = excelExportService;
        _pdfService = pdfService;
    }




    // تقرير الأرصدة
    [HttpGet]
    public async Task<IActionResult> GetReport(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetReportAsync(
                filter,
                cancellationToken);


        return Ok(result);
    }




    // ملخص الأرصدة
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetSummaryAsync(
                filter,
                cancellationToken);


        return Ok(result);
    }


    // =========================================================
    // EXCEL EXPORTS
    // =========================================================

    [HttpGet("export")]
    public async Task<IActionResult> ExportReport(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService.ExportReportAsync(
                filter,
                cancellationToken);

        var fileName =
            BuildFileName(filter, ".xlsx");

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    [HttpGet("export/summary")]
    public async Task<IActionResult> ExportSummary(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService.ExportSummaryAsync(
                filter,
                cancellationToken);

        var fileName =
            BuildFileName(filter, ".xlsx");

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    // =========================================================
    // PDF EXPORTS
    // =========================================================

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportReportPdf(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _pdfService.GenerateReportAsync(
                filter,
                cancellationToken);

        var fileName =
            BuildFileName(filter, ".pdf");

        return File(
            file,
            "application/pdf",
            fileName);
    }


    [HttpGet("export/summary/pdf")]
    public async Task<IActionResult> ExportSummaryPdf(
        [FromQuery] LeaveBalanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _pdfService.GenerateSummaryAsync(
                filter,
                cancellationToken);

        var fileName =
            BuildFileName(filter, ".pdf");

        return File(
            file,
            "application/pdf",
            fileName);
    }


    // =========================================================
    // FILE NAME BUILDER
    // =========================================================

    private static string BuildFileName(
        LeaveBalanceReportFilterDto filter,
        string extension)
    {
        var parts =
            new List<string>
            {
                "Leave-Balance-Report"
            };


        if (filter.EmployeeId.HasValue)
        {
            parts.Add(
                $"Employee-{filter.EmployeeId.Value}");
        }


        if (filter.DepartmentId.HasValue)
        {
            parts.Add(
                $"Department-{filter.DepartmentId.Value}");
        }


        if (filter.LeaveType.HasValue)
        {
            parts.Add(
                $"Type-{filter.LeaveType.Value}");
        }


        if (filter.Year.HasValue)
        {
            parts.Add(
                $"Year-{filter.Year.Value}");
        }


        return string.Join("-", parts) + extension;
    }
}
