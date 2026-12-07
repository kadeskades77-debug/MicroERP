using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Attendance;

[Route("api/overtime-policies")]
[ApiController]
[Authorize]
public class OvertimePolicyController : ControllerBase
{
    private readonly IOvertimePolicyService _service;


    public OvertimePolicyController(
        IOvertimePolicyService service)
    {
        _service = service;
    }



    [HttpGet]
    [Authorize(Policy = HRPermissions.OvertimePolicy.View)]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAllAsync(
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.OvertimePolicy.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetByIdAsync(
                id,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : NotFound(result);
    }



    [HttpPost]
    [Authorize(Policy = HRPermissions.OvertimePolicy.Create)]
    public async Task<IActionResult> Create(
        CreateOvertimePolicyDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.CreateAsync(
                dto,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.OvertimePolicy.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateOvertimePolicyDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.UpdateAsync(
                id,
                dto,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.OvertimePolicy.Delete)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.DeleteAsync(
                id,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }
}
