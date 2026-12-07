using Micro_ERP.Controllers.Admin;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P6.1 endpoint protection facts for the SuperAdmin portal controller:
// every endpoint is reachable only through the explicitly registered
// "SuperAdminPortalAccess" class-level policy (A2), mutations additionally
// require the exact capability permission (A3), and no action ever uses a
// Roles attribute or a different policy name. Reflection only - no HTTP
// pipeline (Mvc.Testing is not referenced in this solution).
public sealed class SuperAdminPromotionControllerAuthorizationTests
{
    private static readonly Type ControllerType =
        typeof(SuperAdminPromotionController);

    private static readonly string[] ExpectedActions =
    [
        "GetUsers",
        "Promote",
        "GrantPromoter",
        "RevokePromoter",
        "GrantPromotionManager",
        "RevokePromotionManager",
    ];

    private static MethodInfo Action(string name)
    {
        var method = ControllerType.GetMethod(name);

        Assert.NotNull(method);

        return method!;
    }

    private static AuthorizeAttribute[] MethodAuthorize(string name) =>
        Action(name)
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .ToArray();

    // ---------------------------------------------------------------
    // Class-level metadata.
    // ---------------------------------------------------------------

    [Fact]
    public void Controller_ClassLevel_RequiresAuthenticatedUser()
    {
        var authorize = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .ToList();

        Assert.Contains(authorize, a =>
            string.IsNullOrEmpty(a.Roles) &&
            string.IsNullOrEmpty(a.Policy));
    }

    [Fact]
    public void Controller_ClassLevel_RequiresSuperAdminPortalAccessPolicy()
    {
        var policyAuthorize = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .Single(a => !string.IsNullOrEmpty(a.Policy));

        // Exact policy name is part of the contract: it must match the
        // policy registered in Program.cs so the registered policy (not
        // the permission policy-name fallback) is resolved.
        Assert.Equal(
            SystemPolicies.SuperAdminPortalAccess,
            policyAuthorize.Policy);
        Assert.Equal("SuperAdminPortalAccess", policyAuthorize.Policy);
    }

    [Fact]
    public void Controller_RouteTargetsAdminSuperAdminPortal()
    {
        var route = ControllerType.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal("api/admin/superadmin", route!.Template);
    }

    [Fact]
    public void Controller_NeverDeclaresARole()
    {
        var attributes = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .Concat(
                ControllerType
                    .GetMethods(BindingFlags.Public |
                                BindingFlags.Instance |
                                BindingFlags.DeclaredOnly)
                    .SelectMany(m =>
                        m.GetCustomAttributes<AuthorizeAttribute>(true)));

        Assert.NotEmpty(attributes);

        Assert.All(attributes, a =>
            Assert.True(
                string.IsNullOrEmpty(a.Roles),
                $"Unexpected Roles '{a.Roles}' on the portal endpoint."));
    }

    [Fact]
    public void Controller_ExposesExactlyTheDocumentedActions()
    {
        var publicActions = ControllerType
            .GetMethods(BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .OrderBy(x => x)
            .ToArray();

        Assert.Equal(
            ExpectedActions.OrderBy(x => x),
            publicActions);
    }

    // ---------------------------------------------------------------
    // Action-level metadata: verb, route template, capability policy.
    // ---------------------------------------------------------------

    [Fact]
    public void GetUsers_GetUsers_DeclaresNoActionLevelPolicy()
    {
        var get = Action("GetUsers").GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("users", get!.Template);

        // Read endpoint: class-level portal access only.
        Assert.Empty(MethodAuthorize(nameof(SuperAdminPromotionController.GetUsers)));
    }

    [Fact]
    public void Promote_PostUsersPromote_RequiresSuperAdminPromote()
    {
        var post = Action("Promote").GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Equal("users/{userId}/promote", post!.Template);

        var authorize = MethodAuthorize(
            nameof(SuperAdminPromotionController.Promote));

        var policy = Assert.Single(authorize);
        Assert.Equal(SuperAdminPermissions.Promote, policy.Policy);
        Assert.Equal("SuperAdmin.Promote", policy.Policy);
        Assert.True(string.IsNullOrEmpty(policy.Roles));
    }

    [Fact]
    public void GrantPromoter_PostPromoters_RequiresManagePromoters()
    {
        var post =
            Action("GrantPromoter").GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Equal("promoters", post!.Template);

        var authorize = MethodAuthorize(
            nameof(SuperAdminPromotionController.GrantPromoter));

        var policy = Assert.Single(authorize);
        Assert.Equal(SuperAdminPermissions.ManagePromoters, policy.Policy);
        Assert.Equal("SuperAdmin.ManagePromoters", policy.Policy);
        Assert.True(string.IsNullOrEmpty(policy.Roles));
    }

    [Fact]
    public void RevokePromoter_DeletePromotersUserId_RequiresManagePromoters()
    {
        var delete =
            Action("RevokePromoter").GetCustomAttribute<HttpDeleteAttribute>();

        Assert.NotNull(delete);
        Assert.Equal("promoters/{userId}", delete!.Template);

        var authorize = MethodAuthorize(
            nameof(SuperAdminPromotionController.RevokePromoter));

        var policy = Assert.Single(authorize);
        Assert.Equal(SuperAdminPermissions.ManagePromoters, policy.Policy);
        Assert.True(string.IsNullOrEmpty(policy.Roles));
    }

    [Fact]
    public void GrantPromotionManager_PostPromotionManagers_RequiresManagePromoters()
    {
        var post = Action("GrantPromotionManager")
            .GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Equal("promotion-managers", post!.Template);

        var authorize = MethodAuthorize(
            nameof(SuperAdminPromotionController.GrantPromotionManager));

        var policy = Assert.Single(authorize);
        Assert.Equal(SuperAdminPermissions.ManagePromoters, policy.Policy);
        Assert.True(string.IsNullOrEmpty(policy.Roles));
    }

    [Fact]
    public void RevokePromotionManager_DeletePromotionManagersUserId_RequiresManagePromoters()
    {
        var delete = Action("RevokePromotionManager")
            .GetCustomAttribute<HttpDeleteAttribute>();

        Assert.NotNull(delete);
        Assert.Equal("promotion-managers/{userId}", delete!.Template);

        var authorize = MethodAuthorize(
            nameof(SuperAdminPromotionController.RevokePromotionManager));

        var policy = Assert.Single(authorize);
        Assert.Equal(SuperAdminPermissions.ManagePromoters, policy.Policy);
        Assert.True(string.IsNullOrEmpty(policy.Roles));
    }

    // ---------------------------------------------------------------
    // Effective combined metadata (class-level + action-level).
    // ---------------------------------------------------------------

    [Fact]
    public void EveryAction_CombinedMetadata_IsPortalAccessPlusExactCapability()
    {
        var classAuthorize = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .ToList();

        // Class-level: authenticated + SuperAdminPortalAccess.
        Assert.Contains(classAuthorize, a =>
            string.IsNullOrEmpty(a.Roles) &&
            string.IsNullOrEmpty(a.Policy));
        Assert.Contains(classAuthorize, a =>
            a.Policy == SystemPolicies.SuperAdminPortalAccess);

        var allowedActionPolicies = new[]
        {
            SuperAdminPermissions.Promote,
            SuperAdminPermissions.ManagePromoters,
        };

        foreach (var name in ExpectedActions)
        {
            var methodAuthorize = MethodAuthorize(name);

            // Mutations carry exactly one capability policy; the read
            // endpoint carries none and relies on the class-level policy.
            if (name == nameof(SuperAdminPromotionController.GetUsers))
            {
                Assert.Empty(methodAuthorize);
            }
            else
            {
                var actionPolicy = Assert.Single(methodAuthorize);

                Assert.Contains(actionPolicy.Policy!, allowedActionPolicies);
                Assert.True(string.IsNullOrEmpty(actionPolicy.Roles));
            }

            // Effective metadata = class-level attributes + action-level
            // attributes; both layers must be present on every action.
            var effective = classAuthorize
                .Concat(methodAuthorize)
                .ToList();

            Assert.Contains(effective, a =>
                string.IsNullOrEmpty(a.Roles) &&
                string.IsNullOrEmpty(a.Policy));
            Assert.Contains(effective, a =>
                a.Policy == SystemPolicies.SuperAdminPortalAccess);
        }
    }

    // ---------------------------------------------------------------
    // Policy constant contract literals.
    // ---------------------------------------------------------------

    [Fact]
    public void CapabilityPolicyConstants_HaveTheExpectedContractValues()
    {
        Assert.Equal("SuperAdmin.Promote", SuperAdminPermissions.Promote);
        Assert.Equal(
            "SuperAdmin.ManagePromoters",
            SuperAdminPermissions.ManagePromoters);
        Assert.Equal(
            "SuperAdminPortalAccess",
            SystemPolicies.SuperAdminPortalAccess);
    }
}
