using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/leave-policies")]
[ApiController]
[Authorize]
public class LeavePolicyController : ControllerBase
{
    private readonly ILeavePolicyService _service;
    private readonly ILeavePolicyRecalculationService _recalculationService;


    public LeavePolicyController(
        ILeavePolicyService service,
        ILeavePolicyRecalculationService recalculationService)
    {
        _service = service;
        _recalculationService = recalculationService;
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



    // =========================================================
    // Recalculation workflow (Window 1, OD-13):
    // read-only Preview + explicitly confirmed Apply.
    // Permission OD-11: reuse HR.LeavePolicy.Update.
    // =========================================================

    [HttpGet("{id:int}/recalculation/preview")]
    [Authorize(Policy = HRPermissions.LeavePolicy.Update)]
    public async Task<IActionResult> PreviewRecalculation(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _recalculationService.PreviewAsync(
                id,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    [HttpPost("{id:int}/recalculation/apply")]
    [Authorize(Policy = HRPermissions.LeavePolicy.Update)]
    public async Task<IActionResult> ApplyRecalculation(
        int id,
        RecalculationApplyDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _recalculationService.ApplyAsync(
                id,
                dto,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }
}
