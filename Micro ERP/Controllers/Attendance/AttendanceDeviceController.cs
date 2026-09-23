using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Attendance;

[Route("api/hr/attendance-devices")]
[ApiController]
[Authorize]
public class AttendanceDeviceController : BaseApiController
{
    private readonly IAttendanceDeviceService _service;
    private readonly IAttendanceDeviceQueries _queries;

    public AttendanceDeviceController(
        IAttendanceDeviceService service,
        IAttendanceDeviceQueries queries)
    {
        _service = service;
        _queries = queries;
    }

    [HttpGet]
    [Authorize(Policy = HRPermissions.AttendanceDevice.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] bool? isActive,
        [FromQuery] DeviceConnectionType? connectionType,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _service.GetAllPagedAsync(
            search,
            isActive,
            connectionType,
            pageNumber,
            pageSize,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _queries.GetByIdAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpPost]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Create)]
    public async Task<IActionResult> Create(
        CreateAttendanceDeviceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(
            dto,
            cancellationToken);

        if (!result.Success)
            return HandleResult(result);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Data!.Id },
            result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateAttendanceDeviceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(
            id,
            dto,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Delete)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpPut("{id:int}/activate")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Activate(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.ActivateAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpPut("{id:int}/deactivate")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Deactivate(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeactivateAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("lookup")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.View)]
    public async Task<IActionResult> Lookup(
        CancellationToken cancellationToken)
    {
        var result = await _service.GetLookupAsync(
            cancellationToken);

        return HandleResult(result);
    }
}
