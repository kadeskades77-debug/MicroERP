using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Extensions;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/leave-carry-forwards")]
[ApiController]
[Authorize]
public class LeaveCarryForwardsController : ControllerBase
{
    private readonly ILeaveCarryForwardService _service;


    public LeaveCarryForwardsController(
        ILeaveCarryForwardService service)
    {
        _service = service;
    }



    // Get all carry-forward rows (read-only)
    [HttpGet]
    [Authorize(Policy = HRPermissions.LeaveBalance.CarryForward.Approve)]
    public async Task<IActionResult> GetAll(
        int? statusId,
        int? sourceYear,
        int? employeeId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetAllAsync(
            statusId,
            sourceYear,
            employeeId,
            cancellationToken);

        return Ok(result);
    }



    // Get carry-forward row by id
    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.LeaveBalance.CarryForward.Approve)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(
            id,
            cancellationToken);

        return Ok(result);
    }



    // Approve a single pending carry-forward row
    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = HRPermissions.LeaveBalance.CarryForward.Approve)]
    public async Task<IActionResult> Approve(
        int id,
        ApproveCarryForwardDto dto,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await _service.ApproveAsync(
            id,
            dto,
            userId,
            cancellationToken);

        return Ok(result);
    }



    // Approve many pending carry-forward rows in one all-or-nothing operation
    [HttpPost("bulk-approve")]
    [Authorize(Policy = HRPermissions.LeaveBalance.CarryForward.Approve)]
    public async Task<IActionResult> BulkApprove(
        BulkApproveCarryForwardDto dto,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await _service.BulkApproveAsync(
            dto,
            userId,
            cancellationToken);

        return Ok(result);
    }



    // Reject a single pending carry-forward row
    [HttpPost("{id:int}/reject")]
    [Authorize(Policy = HRPermissions.LeaveBalance.CarryForward.Approve)]
    public async Task<IActionResult> Reject(
        int id,
        RejectCarryForwardDto dto,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await _service.RejectAsync(
            id,
            dto,
            userId,
            cancellationToken);

        return Ok(result);
    }
}
