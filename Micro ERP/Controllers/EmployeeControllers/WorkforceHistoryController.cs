using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.WorkforceHistory.DTOs;
using MicroERP.Application.Features.WorkforceHistory.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeControllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class WorkforceHistoryController : BaseApiController
{
    private readonly IWorkforceHistoryService _workforceHistoryService;

    public WorkforceHistoryController(
        IWorkforceHistoryService workforceHistoryService)
    {
        _workforceHistoryService = workforceHistoryService;
    }

    [HttpGet]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var result = await _workforceHistoryService.GetAllAsync(
            cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetById(
        int id, CancellationToken cancellationToken)
    {
        var result = await _workforceHistoryService.GetByIdAsync(
            id, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost]
    [Authorize(Policy = HRPermissions.Employee.Create)]
    public async Task<IActionResult> Create(
        CreateWorkforceHistoryDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _workforceHistoryService.CreateAsync(
            dto, cancellationToken);
        if (!result.Success)
            return HandleResult(result);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Data!.Id },
            result);
    }

    [HttpPatch("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.Update)]
    public async Task<IActionResult> Update(
        int id,
        UpdateWorkforceHistoryDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _workforceHistoryService.UpdateAsync(
            id, dto, cancellationToken);
        return HandleResult(result);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = HRPermissions.Employee.Delete)]
    public async Task<IActionResult> Delete(
        int id, CancellationToken cancellationToken)
    {
        var result = await _workforceHistoryService.DeleteAsync(
            id, cancellationToken);
        return HandleResult(result);
    }
}
