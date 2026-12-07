using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;
using MicroERP.Application.Features.Payrolls.PayrollPolicies.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Payroll;

[Route("api/payroll-policies")]
[ApiController]
[Authorize]
public class PayrollPolicyController : ControllerBase
{
    private readonly IPayrollPolicyService _service;


    public PayrollPolicyController(
        IPayrollPolicyService service)
    {
        _service = service;
    }



    [HttpGet]
    [Authorize(Policy = HRPermissions.PayrollPolicy.View)]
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
    [Authorize(Policy = HRPermissions.PayrollPolicy.View)]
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
            : BadRequest(result);
    }



    [HttpPost]
    [Authorize(Policy = HRPermissions.PayrollPolicy.Create)]
    public async Task<IActionResult> Create(
        CreatePayrollPolicyDto dto,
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
    [Authorize(Policy = HRPermissions.PayrollPolicy.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdatePayrollPolicyDto dto,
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
    [Authorize(Policy = HRPermissions.PayrollPolicy.Delete)]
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
