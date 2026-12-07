using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Micro_ERP.Controllers.Payroll;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class EmployeeLoansController : ControllerBase
{
    private readonly IEmployeeLoanService _service;
    private readonly IEmployeeLoanInstallmentService _installmentService;

    public EmployeeLoansController(
        IEmployeeLoanService service,
        IEmployeeLoanInstallmentService installmentService)
    {
        _service = service;
        _installmentService = installmentService;
    }


    // =========================================================
    // Get All
    // =========================================================

    [HttpGet]
    [Authorize(Policy = HRPermissions.PayrollLoan.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] EmployeeLoanFilterDto filter,
        [FromQuery] PagedRequest request,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetAllAsync(
                filter,
                request,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Get By Id
    // =========================================================

    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.PayrollLoan.View)]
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


    // =========================================================
    // Create Loan
    // =========================================================

    [HttpPost]
    [Authorize(Policy = HRPermissions.PayrollLoan.Create)]
    public async Task<IActionResult> Create(
        [FromBody] CreateEmployeeLoanDto dto,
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


    // =========================================================
    // Update Loan
    // =========================================================

    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Update)]
    public async Task<IActionResult> Update(int id,
        [FromBody] UpdateEmployeeLoanDto dto,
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



    // =========================================================
    // Suspend Loan
    // =========================================================

    [HttpPost("{id:int}/suspend")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Suspend)]
    public async Task<IActionResult> Suspend(
       int id,
       [FromBody] SuspendEmployeeLoanDto dto,
       CancellationToken cancellationToken)
    {
        var userId =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(
                Result.Failure(
                    "User ID was not found."));
        }

        var result =
            await _service.SuspendAsync(
                id,
                userId,
                dto.Reason,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Resume Loan
    // =========================================================

    [HttpPost("{id:int}/resume")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Resume)]
    public async Task<IActionResult> Resume(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.ResumeAsync(
                id,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Cancel Loan
    // =========================================================

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Cancel)]
    public async Task<IActionResult> Cancel(
     int id,
     CancelEmployeeLoanDto dto,
     CancellationToken cancellationToken)
    {
        var userId =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var result =
            await _service.CancelAsync(
                id,
                userId,
                dto.Reason,
                cancellationToken);

        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }


    // =========================================================
    // Submit Early Repayment (Rule E, AD-15)
    // =========================================================

    [HttpPost("{id:int}/early-repayments")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Create)]
    public async Task<IActionResult> CreateEarlyRepayment(
        int id,
        [FromBody] CreateEarlyRepaymentDto dto,
        CancellationToken cancellationToken)
    {
        var userId =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(
                Result.Failure(
                    "User ID was not found."));
        }

        var result =
            await _service.CreateEarlyRepaymentAsync(
                id,
                dto,
                userId,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Approve Early Repayment (Rule E, AD-10/AD-21)
    // =========================================================

    [HttpPost("early-repayments/{requestId:int}/approve")]
    [Authorize(Policy = HRPermissions.PayrollLoan.Approve)]
    public async Task<IActionResult> ApproveEarlyRepayment(
        int requestId,
        CancellationToken cancellationToken)
    {
        var userId =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(
                Result.Failure(
                    "User ID was not found."));
        }

        var result =
            await _service.ApproveEarlyRepaymentAsync(
                requestId,
                userId,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Get Early Repayments by Loan Id (AD-20)
    // =========================================================

    [HttpGet("{id:int}/early-repayments")]
    [Authorize(Policy = HRPermissions.PayrollLoan.View)]
    public async Task<IActionResult> GetEarlyRepayments(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _service.GetEarlyRepaymentsAsync(
                id,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Get Installments by Loan Id
    // =========================================================

    [HttpGet("{loanId:int}/installments")]
    [Authorize(Policy = HRPermissions.PayrollLoan.View)]
    public async Task<IActionResult> GetInstallments(
        int loanId,
        CancellationToken cancellationToken)
    {
        var result =
            await _installmentService.GetByLoanIdAsync(
                loanId,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }


    // =========================================================
    // Get Installment by Id
    // =========================================================

    [HttpGet("installments/{id:int}")]
    [Authorize(Policy = HRPermissions.PayrollLoan.View)]
    public async Task<IActionResult> GetInstallmentById(
        int id,
        CancellationToken cancellationToken)
    {
        var result =
            await _installmentService.GetByIdAsync(
                id,
                cancellationToken);

        return result.Success
            ? Ok(result)
            : NotFound(result);
    }
 
}