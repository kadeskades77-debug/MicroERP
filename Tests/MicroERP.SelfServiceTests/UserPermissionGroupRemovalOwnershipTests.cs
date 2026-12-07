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

// Removal ownership (approved rule): an ordinary actor owns a target
// Permission Group through EITHER direct UserPermissionAssignment
// membership OR role-derived membership (UserRoles ->
// RolePermissionGroups). Generic effective permissions never count.
// Applies to BOTH RemovePermissionGroupFromUserAsync (single) and
// RemoveAllOptionalPermissionGroupsAsync (bulk). Every actor
// (SuperAdmin included) still needs RolePermission.UserPermissionGroup.Delete;
// SuperAdmin bypasses only ownership; Required/Protected groups stay
// enforced; bulk rejects the whole operation when any target is
// unowned (no partial deletion). InMemory harness mirrors
// UserPermissionGroupAssignmentAuthorizationTests.
public sealed class UserPermissionGroupRemovalOwnershipTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public UserPermissionGroupRemovalOwnershipTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"user-permission-group-removal-ownership-{Guid.NewGuid()}")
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

    private PermissionGroup SeedPermissionGroup(
        string key,
        bool isRequired = false)
    {
        var group = new PermissionGroup
        {
            Name = key,
            Key = key,
            IsSystem = true,
            IsRequired = isRequired,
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

    private void LinkRoleToGroup(string roleId, int permissionGroupId)
    {
        _context.RolePermissionGroups.Add(new RolePermissionGroup
        {
            RoleId = roleId,
            PermissionGroupId = permissionGroupId,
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

    private static StubAuthorizationManager WithDeletePermission()
    {
        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserPermissionGroup.Delete);
        return authorization;
    }

    private static RemoveUserPermissionGroupDto RemovalDto(
        string userId,
        string key) =>
        new()
        {
            UserId = userId,
            PermissionGroupKey = key,
        };

    // ===============================================================
    // Single removal: RemovePermissionGroupFromUserAsync
    // ===============================================================

    // ---------------------------------------------------------------
    // 1. Direct membership only -> allowed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_DirectMembershipOnly_Succeeds()
    {
        var group = SeedPermissionGroup("Operations");
        var actor = SeedUser("actor");
        GrantPermissionGroupMembership(actor.Id, group.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.Contains(AuditActions.Delete, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 2. Role-derived membership only -> allowed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_RoleDerivedMembershipOnly_Succeeds()
    {
        var group = SeedPermissionGroup("Operations");
        var actorRole = SeedRole("Operator");
        LinkRoleToGroup(actorRole.Id, group.Id);
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, actorRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.Contains(AuditActions.Delete, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 3. Both sources -> allowed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_BothSources_Succeeds()
    {
        var group = SeedPermissionGroup("Operations");
        var actorRole = SeedRole("Operator");
        LinkRoleToGroup(actorRole.Id, group.Id);
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, actorRole.Id);
        GrantPermissionGroupMembership(actor.Id, group.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
    }

    // ---------------------------------------------------------------
    // 4. Neither source -> rejected; nothing deleted.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_NeitherSource_IsRejected()
    {
        var group = SeedPermissionGroup("Operations");
        var actor = SeedUser("actor");
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.False(result.Success);
        Assert.Contains(
            "not allowed to remove",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 5. SuperAdmin WITHOUT the Delete permission -> denied
    //    (the ownership bypass never covers the permission).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_SuperAdminWithoutDeletePermission_IsDenied()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedPermissionGroup("Operations");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 6. SuperAdmin WITH the Delete permission but WITHOUT ownership
    //    -> allowed (ownership bypass only).
    // ---------------------------------------------------------------

    [Fact]
    public async Task
        Remove_SuperAdminWithDeletePermissionWithoutOwnership_Succeeds()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedPermissionGroup("Operations");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Operations"));

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.False(UserHasPermissionGroup(actor.Id, "Operations"));
    }

    // ---------------------------------------------------------------
    // 7. Required group stays enforced (even with ownership).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_RequiredGroup_IsRejected()
    {
        var group = SeedPermissionGroup("Base", isRequired: true);
        var actor = SeedUser("actor");
        GrantPermissionGroupMembership(actor.Id, group.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, "Base"));

        Assert.False(result.Success);
        Assert.Contains(
            "required",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasPermissionGroup(target.Id, "Base"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 8. Protected group stays enforced (even for SuperAdmin).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_ProtectedGroup_IsRejectedEvenForSuperAdmin()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedPermissionGroup(SuperAdminKeys.Group);
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemovePermissionGroupFromUserAsync(
            RemovalDto(target.Id, SuperAdminKeys.Group));

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group));
        Assert.Empty(audit.Actions);
    }

    // ===============================================================
    // Bulk removal: RemoveAllOptionalPermissionGroupsAsync
    // ===============================================================

    // ---------------------------------------------------------------
    // 9. Mixed ownership -> the ENTIRE operation is rejected and
    //    nothing is deleted (no partial removal).
    // ---------------------------------------------------------------

    [Fact]
    public async Task RemoveAll_MixedOwnership_IsRejected_NothingDeleted()
    {
        var ownedGroup = SeedPermissionGroup("Operations");
        var unownedGroup = SeedPermissionGroup("Payroll");
        var actor = SeedUser("actor");
        GrantPermissionGroupMembership(actor.Id, ownedGroup.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, ownedGroup.Id);
        GrantPermissionGroupMembership(target.Id, unownedGroup.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result =
            await service.RemoveAllOptionalPermissionGroupsAsync(
                target.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "not allowed to remove",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Payroll", result.Message);
        Assert.True(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.True(UserHasPermissionGroup(target.Id, "Payroll"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 10. All targets owned through either source -> succeeds;
    //     Required and Protected groups remain untouched.
    // ---------------------------------------------------------------

    [Fact]
    public async Task
        RemoveAll_AllOwnedThroughEitherSource_Succeeds_RequiredAndProtectedUntouched()
    {
        var directOwned = SeedPermissionGroup("Operations");
        var roleOwned = SeedPermissionGroup("Payroll");
        var requiredGroup =
            SeedPermissionGroup("Base", isRequired: true);
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);

        var actorRole = SeedRole("Operator");
        LinkRoleToGroup(actorRole.Id, roleOwned.Id);
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, actorRole.Id);
        GrantPermissionGroupMembership(actor.Id, directOwned.Id);

        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, directOwned.Id);
        GrantPermissionGroupMembership(target.Id, roleOwned.Id);
        GrantPermissionGroupMembership(target.Id, requiredGroup.Id);
        GrantPermissionGroupMembership(target.Id, protectedGroup.Id);

        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result =
            await service.RemoveAllOptionalPermissionGroupsAsync(
                target.Id);

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.False(UserHasPermissionGroup(target.Id, "Payroll"));
        Assert.True(UserHasPermissionGroup(target.Id, "Base"));
        Assert.True(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group));
        Assert.Contains(AuditActions.Delete, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 11. SuperAdmin WITHOUT the Delete permission -> denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RemoveAll_SuperAdminWithoutDeletePermission_IsDenied()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedPermissionGroup("Operations");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result =
            await service.RemoveAllOptionalPermissionGroupsAsync(
                target.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 12. SuperAdmin WITH the Delete permission but WITHOUT ownership
    //     -> allowed (ownership bypass only); Required/Protected
    //     groups are still kept.
    // ---------------------------------------------------------------

    [Fact]
    public async Task
        RemoveAll_SuperAdminWithDeletePermissionWithoutOwnership_Succeeds()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedPermissionGroup("Operations");
        var requiredGroup =
            SeedPermissionGroup("Base", isRequired: true);
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);
        GrantPermissionGroupMembership(target.Id, requiredGroup.Id);
        GrantPermissionGroupMembership(target.Id, protectedGroup.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result =
            await service.RemoveAllOptionalPermissionGroupsAsync(
                target.Id);

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Operations"));
        Assert.True(UserHasPermissionGroup(target.Id, "Base"));
        Assert.True(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group));
        Assert.Contains(AuditActions.Delete, audit.Actions);
    }
}
