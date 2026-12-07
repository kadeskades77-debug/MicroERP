using Micro_ERP.Filters;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeControllers;

[Route("api/employees/{employeeId}/bank-accounts")]
[ApiController]
[NoStore]
public class EmployeeBankAccountsController : ControllerBase
{
    private readonly IEmployeeBankAccountService _service;

    public EmployeeBankAccountsController(
        IEmployeeBankAccountService service)
    {
        _service = service;
    }

    [HttpGet]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.View)]
    public async Task<IActionResult> GetAll(
        int employeeId,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByEmployeeIdAsync(
            employeeId,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.View)]
    public async Task<IActionResult> GetById(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(
            employeeId,
            id,
            cancellationToken);

        if (!result.Success)
            return NotFound(result);

        return Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Create)]
    public async Task<IActionResult> Create(
        int employeeId,
        [FromBody] CreateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(
            employeeId,
            dto,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Update)]
    public async Task<IActionResult> Update(
        int employeeId,
        int id,
        [FromBody] UpdateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(
            employeeId,
            id,
            dto,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpPut("{id:int}/primary")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Update)]
    public async Task<IActionResult> SetPrimary(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.SetPrimaryAsync(
            employeeId,
            id,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpPut("{id:int}/activate")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Update)]
    public async Task<IActionResult> Activate(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.ActivateAsync(
            employeeId,
            id,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpPut("{id:int}/deactivate")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Update)]
    public async Task<IActionResult> Deactivate(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeactivateAsync(
            employeeId,
            id,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeBankAccount.Delete)]
    public async Task<IActionResult> Delete(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(
            employeeId,
            id,
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }
}
