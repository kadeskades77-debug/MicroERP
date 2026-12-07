using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Micro_ERP.Controllers.Payroll;


[Route("api/[controller]")]
[ApiController]
[Authorize]
public class PayrollController : ControllerBase
{
    private readonly IPayrollService _payrollService;


    public PayrollController(
        IPayrollService payrollService)
    {
        _payrollService = payrollService;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(
            ClaimTypes.NameIdentifier);
    }

    [HttpPost("period")]
    [Authorize(
        Policy = HRPermissions.Payroll.Create)]
    public async Task<IActionResult> CreatePeriod(
        CreatePayrollPeriodDto dto,
        CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.CreatePeriodAsync(
                dto,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }


    [HttpPut("{periodId:int}")]
    [Authorize(Policy = HRPermissions.Payroll.Update)]
    public async Task<IActionResult> UpdatePeriod(int periodId,
    [FromBody] UpdatePayrollPeriodDto dto,
    CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.UpdatePeriodAsync(
                periodId,
                dto,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("{periodId:int}/generate")]
    [Authorize(
        Policy = HRPermissions.Payroll.Create)]
    public async Task<IActionResult> Generate(int periodId,
        CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.GeneratePayrollAsync(
                periodId,
                cancellationToken);


        return result.Success
            ? Ok(result)
            : StatusCode(GenerateStatusCodeFor(result.Message), result);
    }


    // =========================================================
    // P2 message -> status classifier (approved U-7 mapping).
    //
    // Controlled Result.Failure messages are mapped by their exact
    // service strings (PayrollGenerationReasons); the DEFAULT for any
    // other controlled failure is 400 - a controlled failure is never
    // a 500. The service returns only ONE reason per call, already
    // evaluated in the approved precedence order, so this classifier
    // only translates that single reason:
    //
    //   404 period not found
    //   409 period closed
    //   400 invalid period dates
    //   409 blocking payroll statuses (Draft / Approved / Paid)
    //   422 no active employees
    //   400 invalid / incomplete employee payroll input (default)
    //
    // Unexpected exceptions are NOT caught here: ExceptionMiddleware
    // maps them to 500 with the shared {message} body.
    // =========================================================
    public static int GenerateStatusCodeFor(string message) =>
        message switch
        {
            PayrollGenerationReasons.PeriodNotFound => 404,
            PayrollGenerationReasons.PeriodClosed => 409,
            PayrollGenerationReasons.InvalidDates => 400,
            PayrollGenerationReasons.BlockingStatuses => 409,
            PayrollGenerationReasons.NoActiveEmployees => 422,
            _ => 400,
        };



    [HttpPost("{payrollPeriodId:int}/approvePeriod")]
    [Authorize(
        Policy = HRPermissions.PayrollApproval.Approve)]
    public async Task<IActionResult> ApprovePeriod(int payrollPeriodId,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
        {
            return Unauthorized();
        }

        var result =
            await _payrollService.ApprovePeriodAsync(
                payrollPeriodId,
                userId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("{id:int}/approve")]
    [Authorize(
        Policy = HRPermissions.PayrollApproval.Approve)]
    public async Task<IActionResult> Approve(int id,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
        {
            return Unauthorized();
        }

        var result =
            await _payrollService.ApproveAsync(
                id,
                userId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("{id:int}/reject")]
    [Authorize(
        Policy = HRPermissions.PayrollApproval.Reject)]
    public async Task<IActionResult> Reject(int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.RejectAsync(
                id,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("{payrollPeriodId:int}/rejectPeriod")]
    [Authorize(
        Policy = HRPermissions.PayrollApproval.Reject)]
    public async Task<IActionResult> RejectPeriod(int payrollPeriodId,
        CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.RejectPeriodAsync(
                payrollPeriodId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }



    [HttpPost("{payrollPeriodId:int}/payPeriod")]
    [Authorize(
        Policy = HRPermissions.PayrollPayment.Pay)]
    public async Task<IActionResult> PayPeriod(int payrollPeriodId,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
        {
            return Unauthorized();
        }

        var result =
            await _payrollService.MarkPeriodAsPaidAsync(
                payrollPeriodId,
                userId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }


    [HttpPost("{id:int}/pay")]
    [Authorize(
        Policy = HRPermissions.PayrollPayment.Pay)]
    public async Task<IActionResult> Pay(int id,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        if (userId == null)
        {
            return Unauthorized();
        }

        var result =
            await _payrollService.MarkAsPaidAsync(
                id,
                userId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }


    [HttpPost("{periodId:int}/close")]
    [Authorize(Policy = HRPermissions.Payroll.Update)]
    public async Task<IActionResult> Close(int periodId,
    CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.ClosePeriodAsync(
                periodId,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpPost("{periodId:int}/reopen")]
    [Authorize(Policy = HRPermissions.Payroll.Update)]
    public async Task<IActionResult> Reopen(int periodId,
    CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.ReopenPeriodAsync(
                periodId,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    // =========================================================
    // P2 Stage 2 - Draft Recovery: Draft -> Calculated for the
    // requested period only (status-only, no recalculation).
    // Route parameter only - no Request DTO.
    // =========================================================
    [HttpPost("{periodId:int}/recoverDrafts")]
    [Authorize(
        Policy = HRPermissions.PayrollApproval.Reject)]
    public async Task<IActionResult> RecoverDrafts(int periodId,
    CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.RecoverDraftsAsync(
                periodId,
                cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpDelete("{periodId:int}")]
    [Authorize(Policy = HRPermissions.Payroll.Delete)]
    public async Task<IActionResult> DeletePeriod(int periodId,
    CancellationToken cancellationToken)
    {
        var result =
            await _payrollService.DeletePeriodAsync(
                periodId,
                cancellationToken);


        if (!result.Success)
            return BadRequest(result);


        return Ok(result);
    }
}