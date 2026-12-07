using Micro_ERP.Controllers.Auth;
using MicroERP.Application.Authorization.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// UGR-3B F-04: GET /api/Roles/lookup must be protected by the same
// RolePermission.Role.View policy that guards GET /api/Roles and
// GET /api/Roles/{id}. Before the fix the lookup action only
// inherited the class-level authenticated-only [Authorize], so any
// authenticated principal could enumerate every role id/name.
// Reflection only - no HTTP pipeline (Mvc.Testing is not referenced
// in this solution), matching UserRoleAndUserPermissionController
// AuthorizationTests.
public sealed class RolesControllerAuthorizationTests
{
    private const string ExpectedLookupKey = "RolePermission.Role.View";

    [Fact]
    public void RolesController_HasOnlyAuthenticatedClassLevelAuthorize()
    {
        var authorize = typeof(RolesController)
            .GetCustomAttribute<AuthorizeAttribute>(true);

        Assert.NotNull(authorize);
        Assert.True(string.IsNullOrEmpty(authorize!.Policy));
        Assert.True(string.IsNullOrEmpty(authorize.Roles));

        var route = typeof(RolesController)
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal("api/[controller]", route!.Template);
    }

    [Fact]
    public void Lookup_GetLookup_RequiresRoleViewPolicy()
    {
        var lookup = typeof(RolesController)
            .GetMethod(nameof(RolesController.Lookup));

        Assert.NotNull(lookup);

        var httpGet = lookup!.GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal("lookup", httpGet!.Template);

        var authorize = Assert.Single(
            lookup.GetCustomAttributes<AuthorizeAttribute>(true));

        Assert.Equal(ExpectedLookupKey, authorize.Policy);
        Assert.True(string.IsNullOrEmpty(authorize.Roles));
        Assert.Equal(
            RolePermissionPermissions.Role.View,
            authorize.Policy);
    }

    [Fact]
    public void LookupPolicyConstant_HasTheExpectedKey()
    {
        Assert.Equal(
            ExpectedLookupKey,
            RolePermissionPermissions.Role.View);
    }
}
