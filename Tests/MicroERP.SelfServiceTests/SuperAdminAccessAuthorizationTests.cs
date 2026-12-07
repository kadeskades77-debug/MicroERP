using System.Security.Claims;
using MicroERP.Application;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Requirements;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Domin.Identity;
using MicroERP.Domain.Identity;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P4 Role-only SuperAdmin portal policy:
//  - the SuperAdmin Role is the sole source of SuperAdmin identity;
//  - direct membership in the legacy "SuperAdmin" permission group is
//    NOT identity and grants no portal access by itself;
//  - SuperAdmin.Promote / SuperAdmin.ManagePromoters keep granting
//    portal access without granting SuperAdmin identity;
//  - the policy is registered explicitly so PermissionPolicyProvider
//    resolves it instead of the permission fallback.
public sealed class SuperAdminAccessAuthorizationTests : IDisposable
{
    private readonly string _dbName =
        $"superadmin-access-{Guid.NewGuid()}";

    private readonly ServiceProvider _provider;

    public SuperAdminAccessAuthorizationTests()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddApplication();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(_dbName));
        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());

        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

    private ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_dbName)
            .Options);

    private static ClaimsPrincipal AuthenticatedPrincipal(
        string userId,
        params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
        };

        claims.AddRange(
            roles.Select(role =>
                new Claim(ClaimTypes.Role, role)));

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "TestAuth"));
    }

    private static ClaimsPrincipal UnauthenticatedPrincipal() =>
        new(new ClaimsIdentity());

    private static async Task<AuthorizationHandlerContext> EvaluateAsync(
        SuperAdminAccessAuthorizationHandler handler,
        ClaimsPrincipal user)
    {
        var requirement = new SuperAdminAccessRequirement();

        var authContext = new AuthorizationHandlerContext(
            new IAuthorizationRequirement[] { requirement },
            user,
            resource: null);

        await handler.HandleAsync(authContext);

        return authContext;
    }

    private PermissionGroup SeedLegacySuperAdminGroup(
        ApplicationDbContext context)
    {
        var group = new PermissionGroup
        {
            Name = "Super Admin",
            Key = SuperAdminKeys.Group,
            IsSystem = true,
        };

        context.PermissionGroups.Add(group);

        // An ordinary permission: the legacy group never carries the
        // protected SuperAdmin.* capabilities (A3/A6).
        context.Permissions.Add(new Permission
        {
            Key = "HR.Employee.View",
            Name = "HR Employee View",
        });

        context.SaveChanges();

        context.PermissionGroupPermissions.Add(
            new PermissionGroupPermission
            {
                PermissionGroupId = group.Id,
                PermissionId = context.Permissions
                    .Single(x => x.Key == "HR.Employee.View")
                    .Id,
            });

        context.SaveChanges();

        return group;
    }

    private PermissionGroup SeedCapabilityGroup(
        ApplicationDbContext context,
        string permissionKey)
    {
        var group = new PermissionGroup
        {
            Name = permissionKey,
            Key = $"Test.{permissionKey}",
            IsSystem = false,
        };

        context.PermissionGroups.Add(group);

        context.Permissions.Add(new Permission
        {
            Key = permissionKey,
            Name = permissionKey,
        });

        context.SaveChanges();

        context.PermissionGroupPermissions.Add(
            new PermissionGroupPermission
            {
                PermissionGroupId = group.Id,
                PermissionId = context.Permissions
                    .Single(x => x.Key == permissionKey)
                    .Id,
            });

        context.SaveChanges();

        return group;
    }

    private ApplicationUser SeedUser(
        ApplicationDbContext context,
        string userId)
    {
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = userId,
        };

        context.Users.Add(user);
        context.SaveChanges();

        return user;
    }

    private static void AssignGroup(
        ApplicationDbContext context,
        string userId,
        int groupId)
    {
        context.UserPermissionAssignments.Add(
            new UserPermissionAssignment
            {
                UserId = userId,
                PermissionGroupId = groupId,
            });

        context.SaveChanges();
    }

    private static SuperAdminAccessAuthorizationHandler CreateHandler(
        ApplicationDbContext context) =>
        new(new SuperAdminResolver(context));

    // ---------------------------------------------------------------
    // 1. Role-backed SuperAdmin identity: allowed, with NO resolver
    //    call (null resolver proves the role short-circuit).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_RoleWithoutAnyGroup_AllowsWithoutTouchingTheResolver()
    {
        var handler =
            new SuperAdminAccessAuthorizationHandler(null!);

        var authContext = await EvaluateAsync(
            handler,
            AuthenticatedPrincipal(
                "any-user", SystemRoles.SuperAdmin));

        Assert.True(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // 2 + 6. Group-only membership: NOT identity, NO portal access.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_GroupOnlyMembership_DeniesPortalAccess()
    {
        using var context = CreateContext();
        var group = SeedLegacySuperAdminGroup(context);
        var user = SeedUser(context, "user-direct");

        AssignGroup(context, user.Id, group.Id);

        // Seed sanity: the direct legacy row exists.
        Assert.True(
            context.UserPermissionAssignments.Any(x =>
                x.UserId == user.Id));

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id));

        Assert.False(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // Role + legacy group: the Role wins (allowed).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_RoleAndLegacyGroupMembership_Allows()
    {
        using var context = CreateContext();
        var group = SeedLegacySuperAdminGroup(context);
        var user = SeedUser(context, "user-both");

        AssignGroup(context, user.Id, group.Id);

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id, SystemRoles.SuperAdmin));

        Assert.True(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // 3. Neither Role nor group: denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_NeitherRoleNorGroup_Denies()
    {
        using var context = CreateContext();
        SeedLegacySuperAdminGroup(context);
        var user = SeedUser(context, "user-none");

        Assert.False(
            context.UserPermissionAssignments.Any(x =>
                x.UserId == user.Id));

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id));

        Assert.False(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // 4 + 5. Capability-only (SuperAdmin.Promote): not identity, but
    // portal access is still granted.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_PromoteCapabilityHolder_GetsPortalAccess()
    {
        using var context = CreateContext();
        var group = SeedCapabilityGroup(
            context,
            SuperAdminPermissions.Promote);
        var user = SeedUser(context, "user-promote");

        AssignGroup(context, user.Id, group.Id);

        var resolver = new SuperAdminResolver(context);

        Assert.False(await resolver.IsSuperAdminAsync(user.Id));

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id));

        Assert.True(authContext.HasSucceeded);
    }

    [Fact]
    public async Task Handler_ManagePromotersCapabilityHolder_GetsPortalAccess()
    {
        using var context = CreateContext();
        var group = SeedCapabilityGroup(
            context,
            SuperAdminPermissions.ManagePromoters);
        var user = SeedUser(context, "user-managers");

        AssignGroup(context, user.Id, group.Id);

        var resolver = new SuperAdminResolver(context);

        Assert.False(await resolver.IsSuperAdminAsync(user.Id));

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id));

        Assert.True(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // 6. Legacy group membership plus an approved capability: the
    // capability (not the group) grants the portal access.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_GroupOnlyWithPromoteCapability_AllowsPortalAccess()
    {
        using var context = CreateContext();
        var legacyGroup = SeedLegacySuperAdminGroup(context);
        var capabilityGroup = SeedCapabilityGroup(
            context,
            SuperAdminPermissions.Promote);
        var user = SeedUser(context, "user-group-plus-capability");

        AssignGroup(context, user.Id, legacyGroup.Id);
        AssignGroup(context, user.Id, capabilityGroup.Id);

        var resolver = new SuperAdminResolver(context);

        Assert.False(await resolver.IsSuperAdminAsync(user.Id));
        Assert.True(await resolver.HasPortalAccessAsync(user.Id));

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            AuthenticatedPrincipal(user.Id));

        Assert.True(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // Fail-closed: an unauthenticated principal never succeeds.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_UnauthenticatedPrincipal_Denies()
    {
        using var context = CreateContext();
        SeedLegacySuperAdminGroup(context);

        var authContext = await EvaluateAsync(
            CreateHandler(context),
            UnauthenticatedPrincipal());

        Assert.False(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // Fail-closed: authenticated with no NameIdentifier claim (and no
    // SuperAdmin role) never succeeds; null resolver proves no lookup.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Handler_AuthenticatedWithoutUserIdentifierClaim_Denies()
    {
        var handler =
            new SuperAdminAccessAuthorizationHandler(null!);

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Email, "a@b.c") },
                "TestAuth"));

        var authContext = await EvaluateAsync(handler, principal);

        Assert.False(authContext.HasSucceeded);
    }

    // ---------------------------------------------------------------
    // The policy is registered explicitly with ONLY the custom
    // requirement, so PermissionPolicyProvider resolves the
    // registered policy instead of the PermissionRequirement fallback.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Policy_SuperAdminPortalAccess_IsRegisteredWithSuperAdminAccessRequirement()
    {
        var authorizationOptions = new AuthorizationOptions();

        // Mirrors the AddPolicy call in Program.cs exactly.
        authorizationOptions.AddPolicy(
            SystemPolicies.SuperAdminPortalAccess,
            policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(
                    new SuperAdminAccessRequirement()));

        var provider = new PermissionPolicyProvider(
            Options.Create(authorizationOptions));

        var policy = await provider.GetPolicyAsync(
            SystemPolicies.SuperAdminPortalAccess);

        Assert.NotNull(policy);
        Assert.Contains(
            policy!.Requirements,
            requirement =>
                requirement is SuperAdminAccessRequirement);
        Assert.DoesNotContain(
            policy.Requirements,
            requirement =>
                requirement is PermissionRequirement);
        Assert.Contains(
            policy.Requirements,
            requirement =>
                requirement is DenyAnonymousAuthorizationRequirement);
    }
}
