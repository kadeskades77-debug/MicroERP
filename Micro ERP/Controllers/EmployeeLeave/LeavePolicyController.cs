using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/leave-policies")]
[ApiController]
[Authorize]
public class LeavePolicyController : ControllerBase
{
    private readonly ILeavePolicyService _service;


    public LeavePolicyController(
        ILeavePolicyService service)
    {
        _service = service;
    }



    [HttpGet]
    [Authorize(Policy = HRPermissions.LeavePolicy.View)]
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
    [Authorize(Policy = HRPermissions.LeavePolicy.View)]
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
    [Authorize(Policy = HRPermissions.LeavePolicy.Create)]
    public async Task<IActionResult> Create(
        CreateLeavePolicyDto dto,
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
    [Authorize(Policy = HRPermissions.LeavePolicy.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateLeavePolicyDto dto,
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
    [Authorize(Policy = HRPermissions.LeavePolicy.Delete)]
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
