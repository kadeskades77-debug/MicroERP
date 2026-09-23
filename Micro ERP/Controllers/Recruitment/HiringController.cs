using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Recruitment.Hiring.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Recruitment;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class HiringController : BaseApiController
{
    private readonly IHiringService _hiringService;

    public HiringController(
        IHiringService hiringService)
    {
        _hiringService = hiringService;
    }

    [HttpPost("{jobApplicationId:int}/hire")]
    [Authorize(
        Policy = RecruitmentPermissions.JobApplication.Hire)]
    public async Task<IActionResult> Hire(
        int jobApplicationId,
        CancellationToken cancellationToken)
    {
        var result =
            await _hiringService.HireAsync(
                jobApplicationId,
                cancellationToken);

        return HandleResult(result);
    }
}
