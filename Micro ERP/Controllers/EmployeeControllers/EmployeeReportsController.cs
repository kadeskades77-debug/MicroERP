using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Employees.Reports.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.EmployeeControllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class EmployeeReportsController : BaseApiController
{
    private readonly IEmployeeReportQueries _queries;

    public EmployeeReportsController(
        IEmployeeReportQueries queries)
    {
        _queries = queries;
    }

    [HttpGet("summary")]
    [Authorize(Policy = HRPermissions.Employee.View)]
    public async Task<IActionResult> GetSummary(
        CancellationToken cancellationToken = default)
    {
        var result = await _queries.GetSummaryAsync(cancellationToken);
        return HandleResult(result);
    }
}
