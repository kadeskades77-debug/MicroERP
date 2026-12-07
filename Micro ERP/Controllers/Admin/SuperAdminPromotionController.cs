using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.DTOs;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.Interfaces;
using MicroERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Admin;

/// <summary>
/// SuperAdmin portal: capability-based management of SuperAdmin promotion.
/// Every endpoint requires the SuperAdminPortalAccess policy (A2) plus the
/// exact capability permission for mutations (A3: the SuperAdmin role alone
/// grants no implicit SuperAdmin.* capability). Domain rules (N1 no
/// self-promotion, A4 audited self-grant, last-manager guard) are enforced
/// inside the service.
/// </summary>
[Route("api/admin/superadmin")]
[ApiController]
[Authorize]
[Authorize(Policy = SystemPolicies.SuperAdminPortalAccess)]
public class SuperAdminPromotionController : BaseApiController
{
    private readonly ISuperAdminPromotionService _service;

    public SuperAdminPromotionController(
        ISuperAdminPromotionService service)
    {
        _service = service;
    }

    /// <summary>Read-only portal user list with capability flags.</summary>
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.GetUsersAsync(cancellationToken));
    }

    /// <summary>Promote a different user to the SuperAdmin role (N1).</summary>
    [HttpPost("users/{userId}/promote")]
    [Authorize(Policy = SuperAdminPermissions.Promote)]
    public async Task<IActionResult> Promote(
        string userId,
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.PromoteToSuperAdminAsync(
                userId,
                cancellationToken));
    }

    /// <summary>Grant the SuperAdminPromoter role (A4: self-grant allowed).</summary>
    [HttpPost("promoters")]
    [Authorize(Policy = SuperAdminPermissions.ManagePromoters)]
    public async Task<IActionResult> GrantPromoter(
        [FromBody] SuperAdminPromotionRequestDto request,
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.GrantPromoterAsync(
                request.UserId,
                cancellationToken));
    }

    /// <summary>Revoke the SuperAdminPromoter role.</summary>
    [HttpDelete("promoters/{userId}")]
    [Authorize(Policy = SuperAdminPermissions.ManagePromoters)]
    public async Task<IActionResult> RevokePromoter(
        string userId,
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.RevokePromoterAsync(
                userId,
                cancellationToken));
    }

    /// <summary>Grant the ManagePromoters carrier group.</summary>
    [HttpPost("promotion-managers")]
    [Authorize(Policy = SuperAdminPermissions.ManagePromoters)]
    public async Task<IActionResult> GrantPromotionManager(
        [FromBody] SuperAdminPromotionRequestDto request,
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.GrantPromotionManagerAsync(
                request.UserId,
                cancellationToken));
    }

    /// <summary>
    /// Revoke the ManagePromoters carrier group; the last holder cannot
    /// be revoked (guard inside the mutation transaction).
    /// </summary>
    [HttpDelete("promotion-managers/{userId}")]
    [Authorize(Policy = SuperAdminPermissions.ManagePromoters)]
    public async Task<IActionResult> RevokePromotionManager(
        string userId,
        CancellationToken cancellationToken)
    {
        return HandleResult(
            await _service.RevokePromotionManagerAsync(
                userId,
                cancellationToken));
    }
}
