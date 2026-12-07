using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// UGR-3B F-03: GET /api/Auth/users/{userId} is guarded only by
// Identity.User.View, yet UserDetailDto carries the target user's
// role membership. GetUserByIdAsync therefore exposes Roles only to
// actors that also hold RolePermission.UserRole.View (the same key
// that guards GET /api/UserRoles/user/{userId}); every other detail
// field stays available to identity-only viewers, so no unrelated
// user-detail functionality regresses. Fail-closed when the actor
// cannot be resolved.
// InMemory harness mirrors UserRoleAssignmentAuthorizationTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class UserDetailDtoRolesExposureTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public UserDetailDtoRolesExposureTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"user-detail-roles-exposure-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
    }

    public void Dispose() => _context.Dispose();

    // ---------------------------------------------------------------
    // Stubs.
    // ---------------------------------------------------------------

    private sealed class FakeCurrentUser : ICurrentUserService
    {
        public string? UserId { get; set; }

        public string? UserName { get; set; }

        public bool IsAuthenticated => UserId is not null;
    }

    private sealed class StubAuthorizationManager
        : IAuthorizationManager
    {
        public List<string> Permissions { get; } = [];

        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId) =>
            Task.FromResult<IReadOnlyList<string>>(
                Permissions);

        public Task ClearUserPermissionsCacheAsync(string userId) =>
            Task.CompletedTask;

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds) =>
            Task.CompletedTask;

        public Task ClearRoleUsersPermissionsCacheAsync(
            string roleId,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<Result<List<EffectivePermissionDto>>>
            GetEffectivePermissionsDetailsAsync(
                string userId,
                CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<List<EffectivePermissionDto>>.Succeeded([]));
    }

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

    private UserManager<ApplicationUser> CreateUserManager()
    {
        var store =
            new UserStore<ApplicationUser, ApplicationRole,
                ApplicationDbContext, string>(_context);

        return new UserManager<ApplicationUser>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<ApplicationUser>>.Instance);
    }

    private IdentityService CreateService(
        FakeCurrentUser currentUser,
        StubAuthorizationManager authorization) =>
        new(
            CreateUserManager(),
            null!,
            null!,
            null!,
            null!,
            authorization,
            null!,
            _context,
            currentUser);

    private ApplicationRole SeedRole(string name)
    {
        var role = new ApplicationRole
        {
            Id = $"role-{name}-{Guid.NewGuid()}",
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
        };

        _context.Roles.Add(role);
        _context.SaveChanges();

        return role;
    }

    private ApplicationUser SeedUser(string id)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = id,
            FullName = id,
            Email = $"{id}@test.local",
            IsActive = true,
        };

        _context.Users.Add(user);
        _context.SaveChanges();

        return user;
    }

    private void GrantRoleMembership(string userId, string roleId)
    {
        _context.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = userId,
            RoleId = roleId,
        });
        _context.SaveChanges();
    }

    // ---------------------------------------------------------------
    // Behavior.
    // ---------------------------------------------------------------

    [Fact]
    public async Task GetUserById_ActorWithUserRoleView_ReceivesRoles()
    {
        var role = SeedRole("Operator");
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        var actor = SeedUser("actor");

        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.View);

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization);

        var result = await service.GetUserByIdAsync(target.Id);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(target.Id, result.Data!.Id);
        Assert.Contains("Operator", result.Data.Roles);
    }

    [Fact]
    public async Task
        GetUserById_ActorWithoutUserRoleView_ReceivesNoRoles_ButOtherFieldsIntact()
    {
        var role = SeedRole("Operator");
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        var actor = SeedUser("actor");

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager());

        var result = await service.GetUserByIdAsync(target.Id);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!.Roles);
        Assert.Equal(target.UserName, result.Data.UserName);
        Assert.Equal(target.Email, result.Data.Email);
        Assert.Equal(target.FullName, result.Data.FullName);
        Assert.True(result.Data.IsActive);
        Assert.NotNull(result.Data.DirectPermissionGroupKeys);
    }

    [Fact]
    public async Task GetUserById_UnresolvedActor_FailsClosedWithNoRoles()
    {
        var role = SeedRole("Operator");
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);

        var service = CreateService(
            new FakeCurrentUser { UserId = null },
            new StubAuthorizationManager());

        var result = await service.GetUserByIdAsync(target.Id);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!.Roles);
        Assert.Equal(target.UserName, result.Data.UserName);
    }
}
