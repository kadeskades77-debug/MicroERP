using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Extensions;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;


namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/special-leaves")]
[ApiController]
public class EmployeeSpecialLeavesController : ControllerBase
{
    private readonly IEmployeeSpecialLeaveService _service;
    private readonly IEmployeeSpecialLeaveQueries _queries;

    public EmployeeSpecialLeavesController(
        IEmployeeSpecialLeaveService service,
        IEmployeeSpecialLeaveQueries queries)
    {
        _service = service;
        _queries = queries;
    }



    [HttpPost]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.Create)]
    public async Task<IActionResult> Create(int employeeId,
        CreateSpecialLeaveDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(
            employeeId,
              User.GetUserId(),
            dto,
            cancellationToken);


        return result.Success
            ? Ok(result)
            : StatusCode(StatusCodeFor(result.Message), result);
    }



    [HttpGet]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.View)]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        // Plain list projection: always 200 (Q15 — no Result envelope to
        // classify; a projection failure propagates to ExceptionMiddleware
        // as 500).
        var result = await _queries.GetAllAsync(
            cancellationToken);


        return Ok(result);
    }



    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.View)]
    public async Task<IActionResult> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _queries.GetByIdAsync(
            id,
            cancellationToken);


        if (result == null)
            return NotFound(new { message = "Special leave not found" });


        return Ok(result);
    }




    [HttpPut("{id:int}/cancel")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.Cancel)]
    public async Task<IActionResult> Cancel(int id,
     CancellationToken cancellationToken)
    {
        var result = await _service.CancelAsync(
            id,
            User.GetUserId(),
            cancellationToken);

        return result.Success
            ? Ok(result)
            : StatusCode(StatusCodeFor(result.Message), result);
    }



    // Q15 (Agent 4): edit endpoint for Agent 3's UpdateAsync contract
    // (single editable field: StartDate). Permission reuses the Create
    // policy — HRPermissions.EmployeeSpecialLeave has no Update constant
    // (HRPermissions.cs:104-109) and permission->role assignment is
    // seeded data this window may not change; a code-only constant would
    // leave the route unusable. A dedicated Update permission is reported
    // as a recommendation in Agent4's report section 10.
    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeSpecialLeave.Create)]
    public async Task<IActionResult> Update(
        int id,
        UpdateSpecialLeaveDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(
            id,
            User.GetUserId(),
            dto,
            cancellationToken);

        return result.Success
            ? Ok(result)
            : StatusCode(StatusCodeFor(result.Message), result);
    }



    /// <summary>
    /// Q15 message->status classifier (Option A). Controlled
    /// <c>Result.Failure</c> messages are mapped by their exact service
    /// strings; the DEFAULT for any unrecognized Failure is 400 — a
    /// controlled Failure is never a 500. Unexpected exceptions are NOT
    /// caught here: <c>ExceptionMiddleware</c> (Program.cs) maps them to
    /// 500 with the shared <c>{message}</c> body.
    /// </summary>
    private static int StatusCodeFor(string message)
    {
        switch (message)
        {
            // 404 — missing employee/leave resource.
            case "Employee not found":
            case "Special leave not found":
            case "Leave policy not found":
                return 404;

            // 409 — state conflicts (overlap, concurrency, gate,
            // idempotency, lifecycle state).
            case "Employee already has another special leave during this period.":
            case "Another special leave operation for this employee is in progress. Please retry.":
            case "The leave balance was modified by another operation. Please retry.":
            case "Marriage leave can only be granted once during employment.":
            case "Only approved requests can be cancelled":
            case "Only approved requests can be edited":
            case "Special leave cannot be cancelled after it has ended.":
            case "Special leave cannot be edited on or after its start date.":
            case "This special leave affects leave balances and cannot be edited. Cancel it and create a new request instead.":
            case "The new period overlaps regular leave days and cannot be edited. Cancel it and create a new request instead.":
            case "Idempotency key was already used for a different operation.":
            case "Duplicate request detected, but the original operation result is unavailable. Please retry.":
                return 409;

            // 400 — invalid request/validation.
            case "Invalid special leave type.":
            case "Special leave requests are not allowed by the leave policy for this type.":
            case "Leave duration exceeds the policy maximum allowed days per request.":
            case "The new start date must be in the future.":
                return 400;
        }

        // Interpolated regular-endpoint Q13 message: "Leave type {X} is a
        // special leave type and cannot be used through the regular leave
        // endpoint." — matched by prefix.
        if (message.StartsWith("Leave type ", StringComparison.Ordinal))
        {
            return 400;
        }

        // Default for any other controlled Failure: 400 (never 500).
        return 400;
    }
}
