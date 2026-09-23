using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Attendance;

[Route("api/hr/employee-attendance-devices")]
[ApiController]
[Authorize]
public class EmployeeAttendanceDeviceController : BaseApiController
{
    private readonly IEmployeeAttendanceDeviceService _service;

    public EmployeeAttendanceDeviceController(
        IEmployeeAttendanceDeviceService service)
    {
        _service = service;
    }

    [HttpPost]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Create(
        CreateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(
            dto,
            cancellationToken);

        if (!result.Success)
            return HandleResult(result);

        return CreatedAtAction(
            nameof(GetByDeviceId),
            new { deviceId = result.Data!.AttendanceDeviceId },
            result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateEmployeeAttendanceDeviceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(
            id,
            dto,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.Update)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("device/{deviceId:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.View)]
    public async Task<IActionResult> GetByDeviceId(
        int deviceId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByDeviceIdAsync(
            deviceId,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("employee/{employeeId:int}")]
    [Authorize(Policy = HRPermissions.AttendanceDevice.View)]
    public async Task<IActionResult> GetByEmployeeId(
        int employeeId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByEmployeeIdAsync(
            employeeId,
            cancellationToken);

        return HandleResult(result);
    }
}
