using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.UserPermissions.DTOs;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Authorization;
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

// E2 permission-group assignment authorization: AddPermissionGroupsAsync
// must require BOTH the assignment permission and direct
// UserPermissionAssignment ownership of every requested group for
// ordinary actors; a SuperAdmin resolved through the shared
// ISuperAdminResolver bypasses only the ownership requirement; the
// portal-only protected-group guard stays effective before any bypass.
// InMemory harness mirrors UserRoleAssignmentAuthorizationTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class UserPermissionGroupAssignmentAuthorizationTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public UserPermissionGroupAssignmentAuthorizationTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"user-permission-group-assignment-auth-{Guid.NewGuid()}")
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

    private sealed class RecordingAuditService : IAuditService
    {
        public List<string> Actions { get; } = [];

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            throw new NotImplementedException();

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            throw new NotImplementedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            throw new NotImplementedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            Actions.Add(action);
            return Task.CompletedTask;
        }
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

    private UserPermissionAssignmentService CreateService(
        FakeCurrentUser currentUser,
        StubAuthorizationManager authorization,
        RecordingAuditService audit) =>
        new(
            _context,
            CreateUserManager(),
            authorization,
            audit,
            currentUser,
            new SuperAdminResolver(_context));

    private ApplicationRole SeedRole(string name)
    {
        var role = new ApplicationRole
        {
            Id = $"role-{name}-{Guid.NewGuid()}",
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            IsSystem = true,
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

    private PermissionGroup SeedPermissionGroup(string key)
    {
        var group = new PermissionGroup
        {
            Name = key,
            Key = key,
            IsSystem = true,
            IsRequired = false,
        };

        _context.PermissionGroups.Add(group);
        _context.SaveChanges();

        return group;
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

    private void GrantPermissionGroupMembership(
        string userId,
        int permissionGroupId)
    {
        _context.UserPermissionAssignments.Add(
            new UserPermissionAssignment
            {
                UserId = userId,
                PermissionGroupId = permissionGroupId,
            });
        _context.SaveChanges();
    }

    private bool UserHasPermissionGroup(string userId, string key) =>
        _context.UserPermissionAssignments.Any(x =>
            x.UserId == userId &&
            _context.PermissionGroups.Any(g =>
                g.Id == x.PermissionGroupId &&
                g.Key == key));

    private static StubAuthorizationManager WithAssignPermission()
    {
        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserPermissionGroup.AssignUsers);
        return authorization;
    }

    // ---------------------------------------------------------------
    // 1. Ordinary actor WITH assignment permission AND direct
    //    ownership of the target group -> allowed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_OrdinaryActorWithPermissionAndOwnership_Succeeds()
    {
        var group = SeedPermissionGroup("HR SelfService");
        var actor = SeedUser("actor");
        GrantPermissionGroupMembership(actor.Id, group.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["HR SelfService"],
            });

        Assert.True(result.Success, result.Message);
        Assert.True(
            UserHasPermissionGroup(target.Id, "HR SelfService"));
        Assert.Contains(
            AuditActions.AssignPermissionGroup, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 2. Ordinary actor WITH assignment permission but WITHOUT
    //    direct ownership of the target group -> denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_OrdinaryActorWithPermissionWithoutOwnership_IsDenied()
    {
        var group = SeedPermissionGroup("HR SelfService");
        var actor = SeedUser("actor");
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["HR SelfService"],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "not allowed to add",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(
            UserHasPermissionGroup(target.Id, "HR SelfService"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 3. Ordinary actor owning the target group but WITHOUT the
    //    assignment permission -> denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_OrdinaryActorWithOwnershipWithoutPermission_IsDenied()
    {
        var group = SeedPermissionGroup("HR SelfService");
        var actor = SeedUser("actor");
        GrantPermissionGroupMembership(actor.Id, group.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["HR SelfService"],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(
            UserHasPermissionGroup(target.Id, "HR SelfService"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 4. SuperAdmin WITH assignment permission but WITHOUT owning
    //    an ordinary target group -> allowed (ownership bypass only).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_SuperAdminWithPermissionWithoutOwnership_Succeeds()
    {
        SeedRole(SuperAdminKeys.Role);
        SeedPermissionGroup("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Operator"],
            });

        Assert.True(result.Success, result.Message);
        Assert.False(
            UserHasPermissionGroup(actor.Id, "Operator"));
        Assert.True(
            UserHasPermissionGroup(target.Id, "Operator"));
        Assert.Contains(
            AuditActions.AssignPermissionGroup, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 5. SuperAdmin WITHOUT the assignment permission -> denied
    //    (the bypass never covers the permission requirement).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_SuperAdminWithoutPermission_IsDenied()
    {
        SeedRole(SuperAdminKeys.Role);
        SeedPermissionGroup("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Operator"],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(
            UserHasPermissionGroup(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 6. Protected SuperAdmin group through the ordinary assignment
    //    path -> denied even for a SuperAdmin holding the assignment
    //    permission (the portal-only guard fires before any bypass).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_ProtectedSuperAdminGroup_IsDeniedEvenForSuperAdmin()
    {
        SeedRole(SuperAdminKeys.Role);
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        GrantPermissionGroupMembership(actor.Id, protectedGroup.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = [SuperAdminKeys.Group],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group));
        Assert.Empty(audit.Actions);
    }
}
