using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeLeave;

[Route("api/employees/{employeeId}/leave-balances")]
[ApiController]
[Authorize]
public class EmployeeLeaveBalancesController : ControllerBase
{
    private readonly IEmployeeLeaveBalanceService _service;


    public EmployeeLeaveBalancesController(
        IEmployeeLeaveBalanceService service)
    {
        _service = service;
    }



    // Get employee leave balances
    [HttpGet]
    [Authorize(Policy = HRPermissions.EmployeeLeaveBalance.View)]
    public async Task<IActionResult> GetByEmployee(int employeeId,[FromQuery] int year,
        CancellationToken cancellationToken)
    {
        var result = await _service.GetByEmployeeAsync(
            employeeId,
            year,
            cancellationToken);


        return Ok(result);
    }



    // Create employee leave balance
    [HttpPost]
    [Authorize(Policy = HRPermissions.EmployeeLeaveBalance.Create)]
    public async Task<IActionResult> Create(
        int employeeId,
        CreateLeaveBalanceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(
            employeeId,
            dto,
            cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    // Update employee leave balance
    [HttpPut("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeLeaveBalance.Update)]
    public async Task<IActionResult> Update(
        int employeeId,
        int id,
        UpdateLeaveBalanceDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(
            id,
            dto,
            cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }



    // Delete employee leave balance
    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.EmployeeLeaveBalance.Delete)]
    public async Task<IActionResult> Delete(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(
            id,
            cancellationToken);


        return result.Success
            ? Ok(result)
            : BadRequest(result);
    }
}