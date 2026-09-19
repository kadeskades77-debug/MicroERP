using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Documents.EmployeeDocuments.DTOs;
using MicroERP.Application.Features.Documents.EmployeeDocuments.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeControllers;

[Route("api/employee-documents")]
[ApiController]
[Authorize(Policy = EmployeeDocumentsPermissions.EmployeeDocuments.View)]
public class EmployeeDocumentDashboardController : ControllerBase
{
    private readonly IEmployeeDocumentQueries _queries;

    public EmployeeDocumentDashboardController(
        IEmployeeDocumentQueries queries)
    {
        _queries = queries;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard(
        CancellationToken cancellationToken)
    {
        var result = await _queries.GetDashboardAsync(
            cancellationToken);

        if (!result.Success)
            return BadRequest(result);

        return Ok(result);
    }
}