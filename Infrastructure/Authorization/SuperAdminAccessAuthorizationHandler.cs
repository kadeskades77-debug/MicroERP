using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Requirements;
using MicroERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;

namespace MicroERP.Infrastructure.Authorization;

public class SuperAdminAccessAuthorizationHandler
    : AuthorizationHandler<SuperAdminAccessRequirement>
{
    private readonly ISuperAdminResolver _resolver;

    public SuperAdminAccessAuthorizationHandler(
        ISuperAdminResolver resolver)
    {
        _resolver = resolver;
    }


    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SuperAdminAccessRequirement requirement)
    {
        // Fail-closed: an unauthenticated principal never succeeds.
        if (context.User?.Identity?.IsAuthenticated != true)
            return;


        // Short-circuit: the SuperAdmin role wins without any DB access,
        // so this path must not touch the DbContext at all.
        if (context.User.IsInRole(SystemRoles.SuperAdmin))
        {
            context.Succeed(requirement);
            return;
        }


        var userId = context.User
            .FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)
            ?.Value;


        // Fail-closed: no resolvable user id means no eligibility lookup.
        if (string.IsNullOrWhiteSpace(userId))
            return;


        // A2: SuperAdmin Role (sole identity source) OR holder of
        // SuperAdmin.Promote / SuperAdmin.ManagePromoters. Legacy
        // SuperAdmin group membership grants no portal access.
        if (await _resolver.HasPortalAccessAsync(userId))
            context.Succeed(requirement);
    }
}
