using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Micro_ERP.Controllers;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Authorization.Auth.Interfaces;
using MicroERP.Domin.Identity;
using MicroERP.Domain.Identity;
using MicroERP.Infrastructure.Settings;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MicroERP.SelfServiceTests;

// G-1 / G-3: real HTTP authorization tests for the SuperAdmin portal.
// These run through the actual TestServer pipeline
// (UseAuthentication -> UseAuthorization -> ExceptionMiddleware -> MVC)
// with real JwtBearer tokens signed by the application's own
// IJwtService, proving what the reflection tests cannot:
//  - anonymous requests are rejected with 401;
//  - the SuperAdmin Role alone is NOT enough for the capability-
//    protected mutations (403) but IS enough for the portal read;
//  - SuperAdmin.Promote grants promote and nothing else;
//  - SuperAdmin.ManagePromoters grants promoter management and
//    nothing else;
//  - identity is resolved from the real NameIdentifier claim and the
//    request reaches SuperAdminResolver (a capability-only 200 cannot
//    be explained by the role short-circuit);
//  - a token without a NameIdentifier claim fails closed (403).
// The DbContext is swapped to a throwaway in-memory database; no SQL
// Server instance, migration or shared MicroERP database is used.
public sealed class SuperAdminPortalHttpAuthorizationTests
    : IClassFixture<SuperAdminPortalHttpFactory>
{
    private const string UsersUrl = "/api/admin/superadmin/users";
    private const string PromotersUrl = "/api/admin/superadmin/promoters";
    private const string PromoteTemplate =
        "/api/admin/superadmin/users/{0}/promote";

    private readonly SuperAdminPortalHttpFactory _factory;
    private readonly SuperAdminPortalSeed _seed;

    public SuperAdminPortalHttpAuthorizationTests(
        SuperAdminPortalHttpFactory factory)
    {
        _factory = factory;
        _seed = factory.Seed();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string? token,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, url);

        if (token is not null)
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(
                    body,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                Encoding.UTF8,
                "application/json");
        }

        return await _factory.CreateClient().SendAsync(request);
    }

    private static async Task<bool> SuccessFlagAsync(
        HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        return doc.RootElement.GetProperty("success").GetBoolean();
    }

    private static string PromoteUrlFor(string userId) =>
        string.Format(PromoteTemplate, userId);

    // ---------------------------------------------------------------
    // Anonymous -> 401 (authentication never happens).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Anonymous_PromoteEndpoint_Returns401()
    {
        var response = await SendAsync(
            HttpMethod.Post,
            PromoteUrlFor(_seed.PromoteTargetId),
            token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_ReadEndpoint_Returns401()
    {
        var response = await SendAsync(
            HttpMethod.Get, UsersUrl, token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------------------------------------------------------------
    // SuperAdmin Role only.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleOnly_ReadEndpoint_Returns200()
    {
        var token = await _factory.TokenAsync(
            _seed.RoleOnlyUserId, SuperAdminKeys.Role);

        var response = await SendAsync(HttpMethod.Get, UsersUrl, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task RoleOnly_Promote_Returns403()
    {
        var token = await _factory.TokenAsync(
            _seed.RoleOnlyUserId, SuperAdminKeys.Role);

        var response = await SendAsync(
            HttpMethod.Post,
            PromoteUrlFor(_seed.PromoteTargetId),
            token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RoleOnly_ManagePromoters_Returns403()
    {
        var token = await _factory.TokenAsync(
            _seed.RoleOnlyUserId, SuperAdminKeys.Role);

        var response = await SendAsync(
            HttpMethod.Post, PromotersUrl, token,
            new { userId = _seed.GrantPromoterTargetId });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---------------------------------------------------------------
    // SuperAdmin.Promote only.
    // ---------------------------------------------------------------

    [Fact]
    public async Task PromoteOnly_Promote_IsAuthorized()
    {
        var token = await _factory.TokenAsync(_seed.PromoteOnlyUserId);

        var response = await SendAsync(
            HttpMethod.Post,
            PromoteUrlFor(_seed.PromoteTargetId),
            token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await SuccessFlagAsync(response));
        Assert.True(_seed.UserHasRole(
            _seed.PromoteTargetId, SuperAdminKeys.Role));
    }

    [Fact]
    public async Task PromoteOnly_ManagePromoters_Returns403()
    {
        var token = await _factory.TokenAsync(_seed.PromoteOnlyUserId);

        var response = await SendAsync(
            HttpMethod.Post, PromotersUrl, token,
            new { userId = _seed.GrantPromoterTargetId });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---------------------------------------------------------------
    // SuperAdmin.ManagePromoters only.
    // ---------------------------------------------------------------

    [Fact]
    public async Task ManagePromotersOnly_Promote_Returns403()
    {
        var token = await _factory.TokenAsync(
            _seed.ManagePromotersOnlyUserId);

        var response = await SendAsync(
            HttpMethod.Post,
            PromoteUrlFor(_seed.PromoteTargetId),
            token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ManagePromotersOnly_ManagePromoters_IsAuthorized()
    {
        var token = await _factory.TokenAsync(
            _seed.ManagePromotersOnlyUserId);

        var response = await SendAsync(
            HttpMethod.Post, PromotersUrl, token,
            new { userId = _seed.GrantPromoterTargetId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await SuccessFlagAsync(response));
        Assert.True(_seed.UserHasRole(
            _seed.GrantPromoterTargetId, SuperAdminKeys.PromoterRole));
    }

    // ---------------------------------------------------------------
    // G-3: identity resolution through the real bearer pipeline.
    // ---------------------------------------------------------------

    [Fact]
    public async Task PromoteOnly_HasNoRoleClaim_SoTheResolverIsTheOnlyPossibleGrant()
    {
        var token = await _factory.TokenAsync(_seed.PromoteOnlyUserId);

        // The capability-only actor carries no role claim at all, so
        // the SuperAdminAccessAuthorizationHandler role short-circuit
        // is impossible: a 200 can only come from the NameIdentifier ->
        // SuperAdminResolver.HasPortalAccessAsync path.
        Assert.DoesNotContain(
            _factory.ReadClaims(token),
            c => c.Type is "role" or ClaimTypes.Role);

        var response = await SendAsync(HttpMethod.Get, UsersUrl, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(_seed.UserHasRole(
            _seed.PromoteOnlyUserId, SuperAdminKeys.Role));
    }

    [Fact]
    public async Task TokenWithoutNameIdentifierClaim_FailsClosed()
    {
        var token = _factory.TokenWithoutNameIdentifier();

        var response = await SendAsync(HttpMethod.Get, UsersUrl, token);

        // Signature is valid (authenticated) but no resolvable user id:
        // both authorization handlers fail closed -> 403, not 200.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Promote_SelfPromotion_IsRejectedByTheRealPipeline()
    {
        var token = await _factory.TokenAsync(_seed.PromoteOnlyUserId);

        var response = await SendAsync(
            HttpMethod.Post,
            PromoteUrlFor(_seed.PromoteOnlyUserId),
            token);

        // 403 here would mean the capability policy failed; the real
        // pipeline authorizes it and the service-level N1 rule rejects
        // it with 400 instead.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await SuccessFlagAsync(response));
        Assert.False(_seed.UserHasRole(
            _seed.PromoteOnlyUserId, SuperAdminKeys.Role));
    }
}

// ---------------------------------------------------------------
// TestServer host: the real Program.cs pipeline over a throwaway
// in-memory database with test-owned JWT settings.
// Virtual (not const) so focused test classes can subclass the host
// with their own isolated store name; the base behavior is unchanged.
// ---------------------------------------------------------------

public class SuperAdminPortalHttpFactory
    : WebApplicationFactory<BaseApiController>
{
    public virtual string DatabaseName =>
        "superadmin-http-authorization";

    private const string TestJwtKey =
        "MicroERP-SuperAdmin-HTTP-Test-Signing-Key-0123456789abcdef";

    private readonly SemaphoreSlim _seedGate = new(1, 1);
    private SuperAdminPortalSeed? _seed;

    static SuperAdminPortalHttpFactory()
    {
        // Program.cs reads JwtSettings:Key from configuration and fails
        // fast when it is absent or too short. It is supplied exactly
        // the way production expects (JwtSettings__Key); this is a
        // process-local test setting, no configuration file is touched.
        Environment.SetEnvironmentVariable("JwtSettings__Key", TestJwtKey);

        // Program.cs fails fast outside Development when the committed
        // connection string still points at LocalDB. A non-LocalDB
        // placeholder satisfies that guard; nothing ever opens it,
        // because ConfigureTestServices swaps the DbContext onto an
        // in-memory database.
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__DefaultConnection",
            "Data Source=superadmin-http-tests-not-a-real-server;" +
            "Initial Catalog=superadmin-http-tests;" +
            "Integrated Security=true;TrustServerCertificate=true");

        // Program.cs also runs a ValidateOnStart guard over
        // TrackingSecurity:HmacKey (base64, >= 32 bytes). The tracking
        // feature is never exercised by these tests; a syntactically
        // valid test-only key satisfies the startup guard.
        Environment.SetEnvironmentVariable(
            "TrackingSecurity__HmacKey",
            Convert.ToBase64String(
                Enumerable.Range(0, 64).Select(i => (byte)i).ToArray()));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("JwtSettings:Key", TestJwtKey);

        builder.ConfigureTestServices(services =>
        {
            // Drop the SQL Server options registered by AddPersistence
            // and re-register the same context on a throwaway in-memory
            // database shared by every scope of this host.
            foreach (var descriptor in services.ToList())
            {
                if (descriptor.ServiceType ==
                        typeof(DbContextOptions<ApplicationDbContext>)
                    || descriptor.ServiceType == typeof(DbContextOptions)
                    || (descriptor.ServiceType.IsGenericType &&
                        descriptor.ServiceType.Name.StartsWith(
                            "IDbContextOptionsConfiguration",
                            StringComparison.Ordinal)))
                {
                    services.Remove(descriptor);
                }
            }

            services.AddDbContext<ApplicationDbContext>(options =>
                options
                    .UseInMemoryDatabase(DatabaseName)
                    .ConfigureWarnings(w =>
                        w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        });
    }

    public SuperAdminPortalSeed Seed()
    {
        if (_seed is not null)
        {
            return _seed;
        }

        _seedGate.Wait();

        try
        {
            return _seed ??= CreateSeed();
        }
        finally
        {
            _seedGate.Release();
        }
    }

    private SuperAdminPortalSeed CreateSeed()
    {
        // Forces the host (and the whole of Program.cs, including its
        // startup seeders) to build.
        CreateClient();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var superAdminRole = db.Roles.Single(r =>
            r.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());

        var promoteGroup = db.PermissionGroups.Single(g =>
            g.Key == SuperAdminKeys.PromoterGroup);
        var managersGroup = db.PermissionGroups.Single(g =>
            g.Key == SuperAdminKeys.PromotionManagersGroup);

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

        MakeUser(HttpSeedIds.RoleOnlyUserId);
        MakeUser(HttpSeedIds.PromoteOnlyUserId);
        MakeUser(HttpSeedIds.ManagePromotersOnlyUserId);
        MakeUser(HttpSeedIds.PromoteTargetId);
        MakeUser(HttpSeedIds.GrantPromoterTargetId);
        db.SaveChanges();

        db.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = HttpSeedIds.RoleOnlyUserId,
            RoleId = superAdminRole.Id,
        });
        db.UserPermissionAssignments.Add(new UserPermissionAssignment
        {
            UserId = HttpSeedIds.PromoteOnlyUserId,
            PermissionGroupId = promoteGroup.Id,
        });
        db.UserPermissionAssignments.Add(new UserPermissionAssignment
        {
            UserId = HttpSeedIds.ManagePromotersOnlyUserId,
            PermissionGroupId = managersGroup.Id,
        });
        db.SaveChanges();

        return new SuperAdminPortalSeed(this);
    }
}

public sealed class SuperAdminPortalSeed
{
    private readonly SuperAdminPortalHttpFactory _factory;

    public SuperAdminPortalSeed(SuperAdminPortalHttpFactory factory) =>
        _factory = factory;

    public string RoleOnlyUserId => HttpSeedIds.RoleOnlyUserId;
    public string PromoteOnlyUserId => HttpSeedIds.PromoteOnlyUserId;
    public string ManagePromotersOnlyUserId =>
        HttpSeedIds.ManagePromotersOnlyUserId;
    public string PromoteTargetId => HttpSeedIds.PromoteTargetId;
    public string GrantPromoterTargetId =>
        HttpSeedIds.GrantPromoterTargetId;

    public bool UserHasRole(string userId, string roleName)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        return db.UserRoles.Any(x =>
            x.UserId == userId &&
            db.Roles.Any(r =>
                r.Id == x.RoleId &&
                r.NormalizedName == roleName.ToUpperInvariant()));
    }
}

internal static class HttpSeedIds
{
    public const string RoleOnlyUserId = "http-role-only";
    public const string PromoteOnlyUserId = "http-promote-only";
    public const string ManagePromotersOnlyUserId =
        "http-manage-promoters-only";
    public const string PromoteTargetId = "http-promote-target";
    public const string GrantPromoterTargetId =
        "http-grant-promoter-target";
}

internal static class SuperAdminPortalHttpAuthExtensions
{
    public static async Task<string> TokenAsync(
        this SuperAdminPortalHttpFactory factory,
        string userId,
        params string[] roles)
    {
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        var db = sp.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.SingleAsync(x => x.Id == userId);
        var jwt = sp.GetRequiredService<IJwtService>();

        return await jwt.GenerateTokenAsync(user, roles.ToList());
    }

    public static IReadOnlyList<Claim> ReadClaims(
        this SuperAdminPortalHttpFactory factory,
        string token)
    {
        return new JwtSecurityTokenHandler()
            .ReadJwtToken(token)
            .Claims
            .ToList();
    }

    public static string TokenWithoutNameIdentifier(
        this SuperAdminPortalHttpFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var settings = scope.ServiceProvider
            .GetRequiredService<IOptions<JwtSettings>>()
            .Value;

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(settings.Key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: new[] { new Claim(ClaimTypes.Email, "no-id@test.local") },
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
