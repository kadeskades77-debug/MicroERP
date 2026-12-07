using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Micro_ERP.Controllers;
using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// G5: HTTP-level wiring tests for the Effective Groups API
// (GET api/UserPermission/{userId}/groups/effective) proven through the
// real TestServer pipeline - UseAuthentication -> UseAuthorization
// (PermissionPolicyProvider + PermissionAuthorizationHandler) -> MVC
// route dispatch -> controller action -> AuthorizationManager - the
// layer the reflection tests cannot reach.
// Reuses the proven SuperAdminPortalHttpFactory host (real Program.cs,
// test-owned JWT settings, throwaway in-memory database); the subclass
// only overrides the store name so this class owns an isolated database
// and cannot observe - or be observed by - the SuperAdmin portal tests.
public sealed class G5EffectiveGroupsHttpFactory
    : SuperAdminPortalHttpFactory
{
    public override string DatabaseName =>
        "g5-effective-groups-http";
}

public sealed class G5EffectiveGroupsHttpTests
    : IClassFixture<G5EffectiveGroupsHttpFactory>
{
    private const string EffectiveUrlTemplate =
        "/api/UserPermission/{0}/groups/effective";

    // Holds Identity.User.View through a direct link to the seeded
    // "User" identity permission group.
    private const string CallerWithViewId = "g5-http-caller-with-view";

    // Authenticated but holds no permissions at all.
    private const string CallerWithoutPermissionId =
        "g5-http-caller-without-permission";

    private const string TargetId = "g5-http-target";
    private const string DirectGroupKey = "G5 HTTP Direct";
    private const string RoleDerivedGroupKey = "G5 HTTP Role Derived";
    private const string RoleName = "G5 Http Role";

    private readonly G5EffectiveGroupsHttpFactory _factory;

    public G5EffectiveGroupsHttpTests(G5EffectiveGroupsHttpFactory factory)
    {
        _factory = factory;
        Seed();
    }

    // Idempotent: the fixture (and host) is shared by both tests while
    // the class instance - and therefore this constructor - runs per
    // test method.
    private void Seed()
    {
        // Forces the host (and the whole of Program.cs, including its
        // startup permission seeders) to build.
        _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        if (db.Users.Any(x => x.Id == CallerWithViewId))
        {
            return;
        }

        // The identity group that carries Identity.User.View is resolved
        // through the seeded permission rows, not through a hardcoded
        // key, so the test fails loudly if the seeder ever stops
        // granting that permission.
        var identityGroup = db.PermissionGroupPermissions
            .Where(x => x.Permission.Key == IdentityPermissions.User.View)
            .Select(x => x.PermissionGroup)
            .First();

        var directGroup = new PermissionGroup
        {
            Key = DirectGroupKey,
            Name = DirectGroupKey,
            IsSystem = true,
        };

        var roleGroup = new PermissionGroup
        {
            Key = RoleDerivedGroupKey,
            Name = RoleDerivedGroupKey,
            IsSystem = true,
        };

        db.PermissionGroups.AddRange(directGroup, roleGroup);

        ApplicationUser MakeUser(string id)
        {
            var user = new ApplicationUser
            {
                Id = id,
                UserName = id,
                FullName = id,
                Email = $"{id}@test.local",
                IsActive = true,
            };

            db.Users.Add(user);
            return user;
        }

        MakeUser(CallerWithViewId);
        MakeUser(CallerWithoutPermissionId);
        MakeUser(TargetId);
        db.SaveChanges();

        var role = new ApplicationRole
        {
            Id = "g5-http-role",
            Name = RoleName,
            NormalizedName = RoleName.ToUpperInvariant(),
            IsSystem = true,
        };

        db.Roles.Add(role);
        db.SaveChanges();

        db.UserPermissionAssignments.Add(new UserPermissionAssignment
        {
            UserId = CallerWithViewId,
            PermissionGroupId = identityGroup.Id,
        });

        db.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = TargetId,
            RoleId = role.Id,
        });

        db.RolePermissionGroups.Add(new RolePermissionGroup
        {
            RoleId = role.Id,
            PermissionGroupId = roleGroup.Id,
        });

        db.UserPermissionAssignments.Add(new UserPermissionAssignment
        {
            UserId = TargetId,
            PermissionGroupId = directGroup.Id,
        });

        db.SaveChanges();
    }

    private async Task<HttpResponseMessage> SendEffectiveGroupsAsync(
        string callerId,
        string targetId)
    {
        var token = await _factory.TokenAsync(callerId);

        var request = new HttpRequestMessage(
            HttpMethod.Get,
            string.Format(EffectiveUrlTemplate, targetId));

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        return await _factory.CreateClient().SendAsync(request);
    }

    // ---------------------------------------------------------------
    // Wiring: authenticated caller holding Identity.User.View reaches
    // controller -> manager and receives the merged sources through the
    // real HTTP pipeline.
    // ---------------------------------------------------------------

    [Fact]
    public async Task AuthorizedCaller_EffectiveGroups_Returns200WithBothSources()
    {
        var response = await SendEffectiveGroupsAsync(
            CallerWithViewId,
            TargetId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());

        var data = doc.RootElement.GetProperty("data");

        var byKey = data.EnumerateArray()
            .ToDictionary(
                x => x.GetProperty("key").GetString()!,
                x => Enum.Parse<EffectivePermissionGroupSource>(
                    x.GetProperty("source").GetString()!,
                    ignoreCase: true));

        Assert.Equal(2, data.GetArrayLength());
        Assert.Equal(
            EffectivePermissionGroupSource.Direct,
            byKey[DirectGroupKey]);
        Assert.Equal(
            EffectivePermissionGroupSource.RoleDerived,
            byKey[RoleDerivedGroupKey]);
    }

    // ---------------------------------------------------------------
    // Data leakage: an authenticated caller without Identity.User.View
    // is rejected by the real policy before the action runs.
    // ---------------------------------------------------------------

    [Fact]
    public async Task AuthenticatedCallerWithoutIdentityUserView_Returns403()
    {
        var response = await SendEffectiveGroupsAsync(
            CallerWithoutPermissionId,
            TargetId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
