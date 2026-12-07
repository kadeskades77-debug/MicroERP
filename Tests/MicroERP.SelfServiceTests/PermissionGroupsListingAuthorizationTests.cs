using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Requirements;
using MicroERP.Application.Common.Models;
using MicroERP.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// E3: GET /api/PermissionGroups (the catalog shown by BOTH the admin
// Permission Groups pages and the user-assignment dialog) is authorized with
// RolePermission.PermissionGroup.View
// ("Allows viewing permission groups", group "PermissionGroup" in
// RolePermissionDefinitionProvider). UserPermissionGroup.View governs the
// user-ASSIGNMENT views (UserPermissionController), not the catalog.
// The frontend dialog gate (UserDetailPage canManageGroups ->
// permissions.rolePermission.permissionGroupView) must equal this key.
//
// Limitation, stated precisely: Mvc.Testing is not referenced anywhere in
// this solution, so no in-memory HTTP pipeline test is possible here.
// Following the established patterns (SelfEvaluationControllerAuthorizationTests,
// SuperAdminAccessAuthorizationTests), controller authorization is asserted
// via reflection on the action's [Authorize(Policy=...)] attribute, policy
// resolution via PermissionPolicyProvider, and the authorize decision via
// PermissionAuthorizationHandler + PermissionRequirement - the exact pair the
// provider builds for this policy name.
public sealed class PermissionGroupsListingAuthorizationTests
{
    // The exact string both sides of the contract must carry. A drift on
    // either side fails one of the tests below.
    private const string ExpectedListingKey =
        "RolePermission.PermissionGroup.View";

    // ---------------------------------------------------------------
    // Endpoint contract (reflection on the action attribute).
    // ---------------------------------------------------------------

    [Fact]
    public void GetPermissionGroups_DeclaresTheContractListingPolicy()
    {
        var getAll = typeof(Micro_ERP.Controllers.Auth.PermissionGroupsController)
            .GetMethod(nameof(Micro_ERP.Controllers.Auth.PermissionGroupsController.GetAll));

        Assert.NotNull(getAll);

        var authorize = getAll!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedListingKey, authorize!.Policy);
        Assert.Equal(
            RolePermissionPermissions.PermissionGroup.View,
            authorize.Policy);
    }

    [Fact]
    public void GetPermissionGroups_DoesNotUseTheAssignmentViewPolicy()
    {
        var getAll = typeof(Micro_ERP.Controllers.Auth.PermissionGroupsController)
            .GetMethod(nameof(Micro_ERP.Controllers.Auth.PermissionGroupsController.GetAll));

        var authorize = getAll!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotEqual(
            RolePermissionPermissions.UserPermissionGroup.View,
            authorize!.Policy);
    }

    // ---------------------------------------------------------------
    // Permission constants (contract literals).
    // ---------------------------------------------------------------

    [Fact]
    public void ListingContractConstant_HasTheExpectedKey()
    {
        Assert.Equal(
            ExpectedListingKey,
            RolePermissionPermissions.PermissionGroup.View);
    }

    [Fact]
    public void ListingContractConstant_IsDistinctFromTheAssignmentViewKey()
    {
        Assert.NotEqual(
            RolePermissionPermissions.PermissionGroup.View,
            RolePermissionPermissions.UserPermissionGroup.View);
        Assert.Equal(
            "RolePermission.UserPermissionGroup.View",
            RolePermissionPermissions.UserPermissionGroup.View);
    }

    // ---------------------------------------------------------------
    // Policy resolution: one policy name = exactly one permission key.
    // ---------------------------------------------------------------

    [Fact]
    public async Task PermissionPolicyProvider_ResolvesTheListingPolicyToASinglePermissionRequirement()
    {
        var provider = new PermissionPolicyProvider(
            Options.Create(new AuthorizationOptions()));

        var policy = await provider.GetPolicyAsync(
            RolePermissionPermissions.PermissionGroup.View);

        Assert.NotNull(policy);

        var requirements = policy!.Requirements
            .OfType<PermissionRequirement>()
            .ToArray();

        Assert.Single(requirements);
        Assert.Equal(ExpectedListingKey, requirements[0].Permission);
    }

    // ---------------------------------------------------------------
    // Authorize decision at the handler level.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_ActorHoldingTheListingPermission_IsAuthorized()
    {
        var handler = new PermissionAuthorizationHandler(
            new StubAuthorizationManager(ExpectedListingKey));

        var authContext = await EvaluateAsync(
            handler,
            Principal("user-with-listing"),
            ExpectedListingKey);

        Assert.True(authContext.HasSucceeded);
    }

    [Fact]
    public async Task Handler_ActorHoldingOnlyAssignmentPermissions_IsRejected()
    {
        // The E3 mismatch class: UserPermissionGroup.View + AssignUsers must
        // NOT satisfy the catalog listing requirement.
        var handler = new PermissionAuthorizationHandler(
            new StubAuthorizationManager(
                RolePermissionPermissions.UserPermissionGroup.View,
                RolePermissionPermissions.UserPermissionGroup.AssignUsers));

        var authContext = await EvaluateAsync(
            handler,
            Principal("assignment-only"),
            ExpectedListingKey);

        Assert.False(authContext.HasSucceeded);
    }

    [Fact]
    public async Task Handler_ActorWithoutAnyPermission_IsRejected()
    {
        var handler = new PermissionAuthorizationHandler(
            new StubAuthorizationManager());

        var authContext = await EvaluateAsync(
            handler,
            Principal("no-permissions"),
            ExpectedListingKey);

        Assert.False(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // Frontend mirror: the dialog gate constant and the gate expression
    // in UserDetailPage must carry the same key as the backend policy.
    // Gracefully no-ops when the frontend checkout is not present next
    // to this repository (the literal contract is still pinned above).
    // ---------------------------------------------------------------

    [Fact]
    public void FrontendDialogGate_MirrorsTheBackendListingPolicyKey()
    {
        var permissionsTs = FindFrontendFile(
            "src", "app", "authorization", "permissions.ts");

        if (permissionsTs is null)
            return;

        Assert.Contains(
            $"permissionGroupView: \"{ExpectedListingKey}\"",
            File.ReadAllText(permissionsTs));

        var pageTs = FindFrontendFile(
            "src",
            "features",
            "access-management",
            "users",
            "pages",
            "UserDetailPage.tsx");

        if (pageTs is null)
            return;

        var page = File.ReadAllText(pageTs);

        var gate = Regex.Match(
            page,
            @"canManageGroups\s*=\s*hasPermission\([\s\S]*?permissions\.rolePermission\.(\w+)");

        Assert.True(
            gate.Success,
            "canManageGroups gate not found in UserDetailPage.tsx");
        Assert.Equal("permissionGroupView", gate.Groups[1].Value);
    }

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

    private static async Task<AuthorizationHandlerContext> EvaluateAsync(
        PermissionAuthorizationHandler handler,
        ClaimsPrincipal user,
        string requiredPermission)
    {
        var requirement = new PermissionRequirement(requiredPermission);

        var authContext = new AuthorizationHandlerContext(
            new IAuthorizationRequirement[] { requirement },
            user,
            resource: null);

        await handler.HandleAsync(authContext);

        return authContext;
    }

    private static ClaimsPrincipal Principal(string userId) =>
        new(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, userId) },
            "TestAuth"));

    private static string? FindFrontendFile(params string[] relativeParts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var roots = new List<string> { dir.FullName };

            if (dir.Parent is not null)
                roots.Add(dir.Parent.FullName);

            foreach (var root in roots)
            {
                var candidate = Path.Combine(
                    new[] { root, "MicroERP.Frontend" }
                        .Concat(relativeParts)
                        .ToArray());

                if (File.Exists(candidate))
                    return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private sealed class StubAuthorizationManager : IAuthorizationManager
    {
        private readonly IReadOnlyList<string> _permissions;

        public StubAuthorizationManager(params string[] permissions)
        {
            _permissions = permissions;
        }

        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId) =>
            Task.FromResult(_permissions);

        public Task<Result<List<EffectivePermissionDto>>>
            GetEffectivePermissionsDetailsAsync(
                string userId,
                CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ClearUserPermissionsCacheAsync(string userId) =>
            throw new NotSupportedException();

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds) =>
            throw new NotSupportedException();

        public Task ClearRoleUsersPermissionsCacheAsync(
            string roleId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
