using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Report;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Attendance;

[Route("api/[controller]")]
[ApiController]
public class AttendanceReportController : ControllerBase
{
    private readonly IAttendanceReportQueries _service;
    private readonly IAttendanceReportExcelExportService _exportService;


    public AttendanceReportController(
        IAttendanceReportQueries service,
        IAttendanceReportExcelExportService exportService)
    {
        _service = service;
        _exportService = exportService;
    }



    [HttpGet]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> Get(
        [FromQuery] AttendanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAttendanceReportAsync(
                filter,
                cancellationToken);



        if (!result.Success)
            return BadRequest(result);



        return Ok(result);
    }

    [HttpGet("paged")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] AttendanceReportFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAttendanceReportPagedAsync(
                filter,
                request,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("late")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetLateReport(
    [FromQuery] LateAttendanceFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _service.GetLateReportAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("late/paged")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetLateReportPaged(
        [FromQuery] LateAttendanceFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetLateReportPagedAsync(
                filter,
                request,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("absent")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetAbsentReport(
    [FromQuery] AbsentAttendanceFilterDto filter,
    CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAbsentReportAsync(
                filter,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }

    [HttpGet("absent/paged")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetAbsentReportPaged(
        [FromQuery] AbsentAttendanceFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAbsentReportPagedAsync(
                filter,
                request,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("top-late")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetTopLateEmployees(
  [FromQuery] DateOnly? from,
  [FromQuery] DateOnly? to,
  [FromQuery] int top = 10,
  CancellationToken cancellationToken = default)
    {
        var result =
            await _service.GetTopLateEmployeesAsync(
                from,
                to,
                top,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("top-absent")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> GetTopAbsentEmployees(
    [FromQuery] DateOnly? from,
    [FromQuery] DateOnly? to,
    [FromQuery] int top = 10,
    CancellationToken cancellationToken = default)
    {
        var result =
            await _service.GetTopAbsentEmployeesAsync(
                from,
                to,
                top,
                cancellationToken);

        return Ok(result);
    }

    //======================== Exports ====================

    [HttpGet("export")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> ExportAttendanceReport(
        [FromQuery] AttendanceReportFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _exportService.ExportAttendanceReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        return File(
            result.Data!,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"AttendanceReport_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export-late")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> ExportLateReport(
        [FromQuery] LateAttendanceFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _exportService.ExportLateReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        return File(
            result.Data!,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"LateReport_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export-absent")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> ExportAbsentReport(
        [FromQuery] AbsentAttendanceFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result =
            await _exportService.ExportAbsentReportAsync(
                filter,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        return File(
            result.Data!,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"AbsentReport_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export-top-late")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> ExportTopLateEmployees(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int top = 10,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _exportService.ExportTopLateEmployeesAsync(
                from,
                to,
                top,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        return File(
            result.Data!,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"TopLateEmployees_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("export-top-absent")]
    [Authorize(Policy = HRPermissions.Attendance.View)]
    public async Task<IActionResult> ExportTopAbsentEmployees(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int top = 10,
        CancellationToken cancellationToken = default)
    {
        var result =
            await _exportService.ExportTopAbsentEmployeesAsync(
                from,
                to,
                top,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result.Message);

        return File(
            result.Data!,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"TopAbsentEmployees_{DateTime.Now:yyyyMMdd}.xlsx");
    }
}