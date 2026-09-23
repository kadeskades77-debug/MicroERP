using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Departments.Interfaces;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;


[Route("api/special-leave-reports")]
[ApiController]
[Authorize(Policy = HRPermissions.EmployeeSpecialLeave.View)]
public class EmployeeSpecialLeaveReportsController
    : ControllerBase
{
    private readonly IEmployeeSpecialLeaveReportQueries _queries;
    private readonly ISpecialLeaveExcelExportService _excelExportService;
    private readonly ISpecialLeavePdfService _pdfService;
    private readonly IDepartmentQueries _departmentQueries;
    private readonly IEmployeeQueries _employeeQueries;


    public EmployeeSpecialLeaveReportsController(
        IEmployeeSpecialLeaveReportQueries queries,
        ISpecialLeaveExcelExportService excelExportService,
        ISpecialLeavePdfService pdfService,
        IDepartmentQueries departmentQueries,
        IEmployeeQueries employeeQueries)
    {
        _queries = queries;
        _excelExportService = excelExportService;
        _pdfService = pdfService;
        _departmentQueries = departmentQueries;
        _employeeQueries = employeeQueries;
    }



    [HttpGet]
    public async Task<IActionResult> GetReport(
        [FromQuery] SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _queries.GetReportAsync(
                filter,
                cancellationToken);


        return Ok(result);
    }


    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] SpecialLeaveReportFilterDto filter,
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
        [FromQuery] SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService.ExportReportAsync(
                filter,
                cancellationToken);

        var fileName =
            await BuildFileName(filter, ".xlsx");

        return File(
            file,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }


    [HttpGet("export/summary")]
    public async Task<IActionResult> ExportSummary(
        [FromQuery] SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _excelExportService.ExportSummaryAsync(
                filter,
                cancellationToken);

        var fileName =
            await BuildFileName(filter, ".xlsx");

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
        [FromQuery] SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _pdfService.GenerateReportAsync(
                filter,
                cancellationToken);

        var fileName =
            await BuildFileName(filter, ".pdf");

        return File(
            file,
            "application/pdf",
            fileName);
    }


    [HttpGet("export/summary/pdf")]
    public async Task<IActionResult> ExportSummaryPdf(
        [FromQuery] SpecialLeaveReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var file =
            await _pdfService.GenerateSummaryAsync(
                filter,
                cancellationToken);

        var fileName =
            await BuildFileName(filter, ".pdf");

        return File(
            file,
            "application/pdf",
            fileName);
    }


    // =========================================================
    // FILE NAME BUILDER
    // =========================================================

    private async Task<string> BuildFileName(
        SpecialLeaveReportFilterDto filter,
        string extension)
    {
        var parts =
            new List<string>
            {
                "Special-Leave-Report"
            };


        if (filter.DepartmentId.HasValue)
        {
            var department =
                await _departmentQueries.GetByIdAsync(
                    filter.DepartmentId.Value);

            if (department != null)
            {
                parts.Add(
                    $"Department-{department.NameEn}");
            }
        }


        if (filter.EmployeeId.HasValue)
        {
            var employee =
                await _employeeQueries.GetByIdAsync(
                    filter.EmployeeId.Value);

            if (employee?.User != null)
            {
                parts.Add(
                    $"Employee-{employee.User.FullName}");
            }
        }


        if (filter.Type.HasValue)
        {
            parts.Add(
                $"Type-{filter.Type.Value}");
        }


        if (filter.Status.HasValue)
        {
            parts.Add(
                $"Status-{filter.Status.Value}");
        }


        if (filter.Year.HasValue)
        {
            parts.Add(
                $"Year-{filter.Year.Value}");
        }


        if (filter.FromDate.HasValue)
        {
            parts.Add(
                $"From-{filter.FromDate.Value:yyyy-MM-dd}");
        }


        if (filter.ToDate.HasValue)
        {
            parts.Add(
                $"To-{filter.ToDate.Value:yyyy-MM-dd}");
        }


        return string.Join("-", parts) + extension;
    }
}
