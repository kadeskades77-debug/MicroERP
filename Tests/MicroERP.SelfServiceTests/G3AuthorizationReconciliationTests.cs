using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.DTOs;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Services;
using MicroERP.Application.Features.Authorization.Roles.DTOs;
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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Xunit;

namespace MicroERP.SelfServiceTests;

// G3 backend authorization reconciliation:
//  - Rule A: linking a group to a role removes overlapping direct
//    UserPermissionAssignment rows of the role's members (Option A
//    permanent removal) with one batched AutoRemovePermissionGroup
//    audit entry.
//  - Rule B/D: assigning/replacing roles removes the target user's
//    direct rows inherited through the added/final role set, never
//    touching portal-managed protected group keys (R3).
//  - Rule C: direct assignment of a group already inherited through
//    the target user's roles is rejected; a required group satisfied
//    by inheritance does not need a direct row.
//  - Cache invalidation happens only after a successful commit and
//    never runs for failed operations.
//  - Effective permission groups merge direct + role-derived sources.
// InMemory harness mirrors UserPermissionGroupAssignmentAuthorizationTests
// (no application start, no migrations, no shared MicroERP database).
// The shared sp_getapplock helper no-ops on the InMemory provider.
public sealed class G3AuthorizationReconciliationTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public G3AuthorizationReconciliationTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"g3-authz-reconciliation-{Guid.NewGuid()}")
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

    private sealed class RecordingAuthorizationManager
        : IAuthorizationManager
    {
        public List<string> Permissions { get; } = [];

        public List<string> UserCacheClears { get; } = [];

        public List<string> RoleCacheClears { get; } = [];

        public List<IReadOnlyCollection<string>> UsersCacheClears { get; } = [];

        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId) =>
            Task.FromResult<IReadOnlyList<string>>(
                Permissions);

        public Task ClearUserPermissionsCacheAsync(string userId)
        {
            UserCacheClears.Add(userId);
            return Task.CompletedTask;
        }

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds)
        {
            UsersCacheClears.Add(userIds.ToList());
            return Task.CompletedTask;
        }

        public Task ClearRoleUsersPermissionsCacheAsync(
            string roleId,
            CancellationToken cancellationToken = default)
        {
            RoleCacheClears.Add(roleId);
            return Task.CompletedTask;
        }

        public Task<Result<List<EffectivePermissionDto>>>
            GetEffectivePermissionsDetailsAsync(
                string userId,
                CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<List<EffectivePermissionDto>>.Succeeded([]));
    }

    private sealed record AuditRecord(
        string Action,
        string? EntityId,
        object? OldValues);

    private sealed class RecordingAuditService : IAuditService
    {
        public List<AuditRecord> Records { get; } = [];

        public List<string> Actions =>
            Records.Select(x => x.Action).ToList();

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            throw new NotImplementedException();

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            throw new NotImplementedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber,
            int pageSize) =>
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
            Records.Add(new AuditRecord(action, entityId, oldValues));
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

    private RoleManager<ApplicationRole> CreateRoleManager()
    {
        var store =
            new RoleStore<ApplicationRole, ApplicationDbContext, string>(
                _context);

        return new RoleManager<ApplicationRole>(
            store,
            Array.Empty<IRoleValidator<ApplicationRole>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<ApplicationRole>>.Instance);
    }

    private UserPermissionAssignmentService CreateUserPermissionService(
        FakeCurrentUser currentUser,
        RecordingAuthorizationManager authorization,
        RecordingAuditService audit) =>
        new(
            _context,
            CreateUserManager(),
            authorization,
            audit,
            currentUser,
            new SuperAdminResolver(_context));

    private RolePermissionGroupService CreateRolePermissionGroupService(
        RecordingAuthorizationManager authorization,
        RecordingAuditService audit) =>
        new(
            _context,
            CreateRoleManager(),
            audit,
            authorization);

    private UserRoleService CreateUserRoleService(
        FakeCurrentUser currentUser,
        RecordingAuthorizationManager authorization,
        RecordingAuditService audit) =>
        new(
            CreateUserManager(),
            CreateRoleManager(),
            authorization,
            audit,
            _context,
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

    private void LinkRoleToGroup(string roleId, int permissionGroupId)
    {
        _context.RolePermissionGroups.Add(new RolePermissionGroup
        {
            RoleId = roleId,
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

    private bool RoleHasPermissionGroup(string roleId, string key) =>
        _context.RolePermissionGroups.Any(x =>
            x.RoleId == roleId &&
            _context.PermissionGroups.Any(g =>
                g.Id == x.PermissionGroupId &&
                g.Key == key));

    // SuperAdmin actor: owns every ordinary role/group implicitly
    // through the shared ISuperAdminResolver bypass.
    private (ApplicationUser User, ApplicationRole Role)
        SeedSuperAdminActor()
    {
        var role = SeedRole(SuperAdminKeys.Role);
        var user = SeedUser($"superadmin-{Guid.NewGuid()}");
        GrantRoleMembership(user.Id, role.Id);

        return (user, role);
    }

    // ---------------------------------------------------------------
    // Rule A - RolePermissionGroupService.Add: overlapping direct
    // assignments of the role's members are permanently removed with
    // ONE batched AutoRemovePermissionGroup audit entry; non-members
    // keep their direct rows.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleGroupAdd_OverlappingDirectAssignments_RemovedWithSingleBatchedAudit()
    {
        var group = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        var memberOne = SeedUser("member-one");
        var memberTwo = SeedUser("member-two");
        var outsider = SeedUser("outsider");

        GrantRoleMembership(memberOne.Id, role.Id);
        GrantRoleMembership(memberTwo.Id, role.Id);
        GrantPermissionGroupMembership(memberOne.Id, group.Id);
        GrantPermissionGroupMembership(memberTwo.Id, group.Id);
        GrantPermissionGroupMembership(outsider.Id, group.Id);

        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        var service = CreateRolePermissionGroupService(
            authorization,
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = role.Id,
                PermissionGroupKeys = ["Finance"],
            });

        Assert.True(result.Success, result.Message);
        Assert.True(RoleHasPermissionGroup(role.Id, "Finance"));

        Assert.False(UserHasPermissionGroup(memberOne.Id, "Finance"));
        Assert.False(UserHasPermissionGroup(memberTwo.Id, "Finance"));
        Assert.True(UserHasPermissionGroup(outsider.Id, "Finance"));

        var autoRemovals = audit.Records
            .Where(x =>
                x.Action == AuditActions.AutoRemovePermissionGroup)
            .ToList();

        Assert.Single(autoRemovals);
        Assert.Equal(role.Id, autoRemovals[0].EntityId);

        var payload = JsonSerializer.Serialize(autoRemovals[0].OldValues);
        Assert.Contains(memberOne.Id, payload);
        Assert.Contains(memberTwo.Id, payload);
        Assert.DoesNotContain(outsider.Id, payload);

        Assert.Contains(
            AuditActions.Update,
            audit.Actions);
        Assert.Contains(role.Id, authorization.RoleCacheClears);
        Assert.Contains(memberOne.Id, authorization.UsersCacheClears.Single());
        Assert.Contains(memberTwo.Id, authorization.UsersCacheClears.Single());
    }

    // ---------------------------------------------------------------
    // Rule C - UserPermissionAssignmentService.Add: a group already
    // inherited through the target user's roles is rejected; the
    // Role-Group link is never removed to make the add succeed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task DirectAdd_GroupInheritedViaRole_IsRejectedWithoutLinkRemoval()
    {
        var group = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, group.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserPermissionGroup.AssignUsers);

        var service = CreateUserPermissionService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Finance"],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "already inherited",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        Assert.False(UserHasPermissionGroup(target.Id, "Finance"));
        Assert.True(RoleHasPermissionGroup(role.Id, "Finance"));
        Assert.Empty(audit.Records);
        Assert.Empty(authorization.UserCacheClears);
    }

    // ---------------------------------------------------------------
    // Rule C - required group satisfied by inheritance: Replace does
    // not require a direct row for the required group.
    // ---------------------------------------------------------------

    [Fact]
    public async Task DirectReplace_RequiredGroupSatisfiedByInheritance_SucceedsWithoutDirectRow()
    {
        var requiredGroup = SeedPermissionGroup("Base", isRequired: true);
        var optionalGroup = SeedPermissionGroup("Reports");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, requiredGroup.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        GrantPermissionGroupMembership(target.Id, optionalGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();

        var service = CreateUserPermissionService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.ReplacePermissionGroupsAsync(
            new UpdateUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Reports"],
            });

        Assert.True(result.Success, result.Message);
        Assert.True(UserHasPermissionGroup(target.Id, "Reports"));
        Assert.False(UserHasPermissionGroup(target.Id, "Base"));
        Assert.Contains(
            AuditActions.ReplacePermissionGroup,
            audit.Actions);
        Assert.Contains(target.Id, authorization.UserCacheClears);
    }

    // ---------------------------------------------------------------
    // Rule C - Replace requesting the inherited required group
    // directly is a conflict; no direct row is created.
    // ---------------------------------------------------------------

    [Fact]
    public async Task DirectReplace_RequestingInheritedRequiredGroup_IsRejected()
    {
        var requiredGroup = SeedPermissionGroup("Base", isRequired: true);
        var optionalGroup = SeedPermissionGroup("Reports");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, requiredGroup.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        GrantPermissionGroupMembership(target.Id, optionalGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();

        var service = CreateUserPermissionService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.ReplacePermissionGroupsAsync(
            new UpdateUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Reports", "Base"],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "already inherited",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasPermissionGroup(target.Id, "Base"));
        Assert.Empty(audit.Records);
        Assert.Empty(authorization.UserCacheClears);
    }

    // ---------------------------------------------------------------
    // Rule B - AssignRoles: the target user's direct rows inherited
    // through the newly added roles are removed and batch-audited;
    // the user cache is cleared only after commit.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleAssign_OverlappingDirectAssignment_RemovedBatchAuditedAndCacheCleared()
    {
        var group = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, group.Id);

        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, group.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);

        var service = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Finance"));

        var autoRemovals = audit.Records
            .Where(x =>
                x.Action == AuditActions.AutoRemovePermissionGroup)
            .ToList();

        Assert.Single(autoRemovals);
        Assert.Equal(target.Id, autoRemovals[0].EntityId);

        var payload = JsonSerializer.Serialize(autoRemovals[0].OldValues);
        Assert.Contains(target.Id, payload);

        Assert.Contains(
            AuditActions.AssignRole,
            audit.Actions);
        Assert.Contains(target.Id, authorization.UserCacheClears);
        Assert.Single(authorization.UserCacheClears);
    }

    // ---------------------------------------------------------------
    // Rule D - ReplaceRoles: reconciliation covers the FINAL role
    // set, removing legacy overlaps for roles the user already had.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleReplace_LegacyOverlapWithFinalSet_Removed()
    {
        var group = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, group.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        GrantPermissionGroupMembership(target.Id, group.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.Replace);

        var service = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [role.Id],
            });

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasPermissionGroup(target.Id, "Finance"));
        Assert.Contains(
            AuditActions.ReplaceRole,
            audit.Actions);
        Assert.Contains(
            AuditActions.AutoRemovePermissionGroup,
            audit.Actions);
        Assert.Contains(target.Id, authorization.UserCacheClears);
    }

    // ---------------------------------------------------------------
    // R3 - portal-managed protected group keys are never removed by
    // reconciliation, even while other overlapping rows are.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleAssign_ProtectedDirectAssignment_IsNeverRemoved()
    {
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);
        var ordinaryGroup = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, ordinaryGroup.Id);

        var target = SeedUser("target");
        GrantPermissionGroupMembership(target.Id, protectedGroup.Id);
        GrantPermissionGroupMembership(target.Id, ordinaryGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);

        var service = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.True(result.Success, result.Message);

        Assert.True(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group),
            "Protected SuperAdmin group row must survive reconciliation.");
        Assert.False(UserHasPermissionGroup(target.Id, "Finance"));
    }

    // ---------------------------------------------------------------
    // Option A permanence: once a direct assignment is automatically
    // removed by reconciliation it is never restored - neither when
    // the Role-Group link is later removed, nor when the user's role
    // membership is later removed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task AutoRemovedDirectAssignment_IsNotRestored_WhenRoleOrLinkRemoved()
    {
        // Path 1: Role-Group link removal must not restore the row.
        // The link is created by AddPermissionGroupsAsync itself,
        // which also triggers the Rule A auto-removal.
        var linkGroup = SeedPermissionGroup("Finance");
        var linkRole = SeedRole("Accountant");

        var linkTarget = SeedUser("link-target");
        GrantRoleMembership(linkTarget.Id, linkRole.Id);
        GrantPermissionGroupMembership(linkTarget.Id, linkGroup.Id);

        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();

        var groupService = CreateRolePermissionGroupService(
            authorization,
            audit);

        var addResult = await groupService.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = linkRole.Id,
                PermissionGroupKeys = ["Finance"],
            });

        Assert.True(addResult.Success, addResult.Message);
        Assert.False(
            UserHasPermissionGroup(linkTarget.Id, "Finance"),
            "Rule A must remove the overlapping direct row.");

        var unlinkResult = await groupService.RemovePermissionGroupAsync(
            new RemoveRolePermissionGroupDto
            {
                RoleId = linkRole.Id,
                PermissionGroupKey = "Finance",
            });

        Assert.True(unlinkResult.Success, unlinkResult.Message);
        Assert.False(RoleHasPermissionGroup(linkRole.Id, "Finance"));

        Assert.False(
            UserHasPermissionGroup(linkTarget.Id, "Finance"),
            "Option A: unlinking the role must never restore the " +
            "automatically removed direct assignment.");

        // Path 2: removing the user's role membership must not
        // restore the row either.
        var roleGroup = SeedPermissionGroup("Ops");
        var roleRole = SeedRole("OpsLead");
        LinkRoleToGroup(roleRole.Id, roleGroup.Id);

        var roleTarget = SeedUser("role-target");
        GrantPermissionGroupMembership(roleTarget.Id, roleGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.Delete);

        var roleService = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var assignResult = await roleService.AssignRolesAsync(
            roleTarget.Id,
            new AssignUserRolesDto { RoleIds = [roleRole.Id] });

        Assert.True(assignResult.Success, assignResult.Message);
        Assert.False(
            UserHasPermissionGroup(roleTarget.Id, "Ops"),
            "Rule B must remove the overlapping direct row.");

        var removeResult = await roleService.RemoveRolesAsync(
            roleTarget.Id,
            new AssignUserRolesDto { RoleIds = [roleRole.Id] });

        Assert.True(removeResult.Success, removeResult.Message);
        Assert.False(
            UserHasPermissionGroup(roleTarget.Id, "Ops"),
            "Option A: removing the role must never restore the " +
            "automatically removed direct assignment.");
    }

    // ---------------------------------------------------------------
    // R3 - protected SuperAdmin group exclusions for the remaining
    // reconciliation paths (mirrors RoleAssign_ProtectedDirectAssignment_...).
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleGroupAdd_ProtectedDirectAssignment_IsNeverRemoved()
    {
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);
        var ordinaryGroup = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        var member = SeedUser("member");

        GrantRoleMembership(member.Id, role.Id);
        GrantPermissionGroupMembership(member.Id, protectedGroup.Id);
        GrantPermissionGroupMembership(member.Id, ordinaryGroup.Id);

        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        var service = CreateRolePermissionGroupService(
            authorization,
            audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = role.Id,
                PermissionGroupKeys = ["Finance"],
            });

        Assert.True(result.Success, result.Message);

        Assert.True(
            UserHasPermissionGroup(member.Id, SuperAdminKeys.Group),
            "Protected SuperAdmin group row must survive Rule A reconciliation.");
        Assert.False(
            UserHasPermissionGroup(member.Id, "Finance"),
            "Ordinary overlapping row must be removed.");
        Assert.True(RoleHasPermissionGroup(role.Id, "Finance"));
    }

    [Fact]
    public async Task RoleReplace_ProtectedDirectAssignment_IsNeverRemoved()
    {
        var protectedGroup =
            SeedPermissionGroup(SuperAdminKeys.Group);
        var ordinaryGroup = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, ordinaryGroup.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        GrantPermissionGroupMembership(target.Id, protectedGroup.Id);
        GrantPermissionGroupMembership(target.Id, ordinaryGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.Replace);

        var service = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        // Final role set = the role the user already holds, so Rule D
        // reconciles the legacy overlap in place.
        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [role.Id],
            });

        Assert.True(result.Success, result.Message);

        Assert.True(
            UserHasPermissionGroup(target.Id, SuperAdminKeys.Group),
            "Protected SuperAdmin group row must survive Rule D reconciliation.");
        Assert.False(
            UserHasPermissionGroup(target.Id, "Finance"),
            "Ordinary overlapping row must be removed.");
        Assert.Contains(
            AuditActions.AutoRemovePermissionGroup,
            audit.Actions);
    }

    // ---------------------------------------------------------------
    // Rule B scope - unrelated direct assignments survive user -> role
    // reconciliation: only rows inherited through the ADDED roles are
    // removed; rows matching nothing on the added roles, and rows for
    // groups of the user's pre-existing roles, are preserved.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RoleAssign_KeepsUnrelatedDirectAssignments_WhileRemovingOverlap()
    {
        var overlapGroup = SeedPermissionGroup("Finance");
        var unrelatedGroup = SeedPermissionGroup("Unrelated");
        var legacyGroup = SeedPermissionGroup("Legacy");

        var assignedRole = SeedRole("Accountant");
        var legacyRole = SeedRole("LegacyRole");
        LinkRoleToGroup(assignedRole.Id, overlapGroup.Id);
        LinkRoleToGroup(legacyRole.Id, legacyGroup.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, legacyRole.Id);
        GrantPermissionGroupMembership(target.Id, overlapGroup.Id);
        GrantPermissionGroupMembership(target.Id, unrelatedGroup.Id);
        GrantPermissionGroupMembership(target.Id, legacyGroup.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);

        var service = CreateUserRoleService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [assignedRole.Id] });

        Assert.True(result.Success, result.Message);

        Assert.False(
            UserHasPermissionGroup(target.Id, "Finance"),
            "Overlap with the added role must be removed.");
        Assert.True(
            UserHasPermissionGroup(target.Id, "Unrelated"),
            "Unrelated direct assignment must be preserved.");
        Assert.True(
            UserHasPermissionGroup(target.Id, "Legacy"),
            "Direct row of a pre-existing (not added) role is outside " +
            "Rule B scope and must be preserved.");

        var autoRemovals = audit.Records
            .Where(x =>
                x.Action == AuditActions.AutoRemovePermissionGroup)
            .ToList();

        Assert.Single(autoRemovals);
        var payload = JsonSerializer.Serialize(autoRemovals[0].OldValues);
        Assert.Contains(
            overlapGroup.Id.ToString(),
            payload);
        Assert.DoesNotContain(
            unrelatedGroup.Id.ToString(),
            payload);
        Assert.DoesNotContain(
            legacyGroup.Id.ToString(),
            payload);
    }

    // ---------------------------------------------------------------
    // Effective permission groups: direct rows union role-derived
    // links, deduplicated by PermissionGroupId with source flags.
    // ---------------------------------------------------------------

    [Fact]
    public async Task EffectiveGroups_MergesDirectAndRoleDerivedSources()
    {
        var directOnly = SeedPermissionGroup("Direct Only");
        var roleOnly = SeedPermissionGroup("Role Only");
        var both = SeedPermissionGroup("Both Sources");

        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, roleOnly.Id);
        LinkRoleToGroup(role.Id, both.Id);

        var user = SeedUser("target");
        GrantRoleMembership(user.Id, role.Id);
        GrantPermissionGroupMembership(user.Id, directOnly.Id);
        GrantPermissionGroupMembership(user.Id, both.Id);

        var manager = new AuthorizationManager(
            _context,
            new MemoryCache(new MemoryCacheOptions()),
            CreateUserManager());

        var result = await manager.GetEffectivePermissionGroupsAsync(
            user.Id);

        Assert.True(result.Success, result.Message);

        var byKey = result.Data!
            .ToDictionary(x => x.Key, x => x.Source);

        Assert.Equal(3, result.Data!.Count);
        Assert.Equal(
            EffectivePermissionGroupSource.Direct,
            byKey["Direct Only"]);
        Assert.Equal(
            EffectivePermissionGroupSource.RoleDerived,
            byKey["Role Only"]);
        Assert.Equal(
            EffectivePermissionGroupSource.Both,
            byKey["Both Sources"]);

        var missing = await manager.GetEffectivePermissionGroupsAsync(
            "no-such-user");

        Assert.False(missing.Success);
        Assert.Equal("User not found.", missing.Message);
    }

    // ---------------------------------------------------------------
    // Effective permission groups: portal-managed protected group keys
    // are part of the response for their holders - the read never
    // filters them out (mutation-side protection stays with R3).
    // ---------------------------------------------------------------

    [Fact]
    public async Task EffectiveGroups_ProtectedSuperAdminGroups_AreIncludedWithSources()
    {
        var protectedDirect = SeedPermissionGroup(SuperAdminKeys.Group);
        var protectedRoleDerived =
            SeedPermissionGroup(SuperAdminKeys.PromoterGroup);
        var ordinary = SeedPermissionGroup("Finance");

        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, protectedRoleDerived.Id);
        LinkRoleToGroup(role.Id, ordinary.Id);

        var user = SeedUser("protected-target");
        GrantRoleMembership(user.Id, role.Id);
        GrantPermissionGroupMembership(user.Id, protectedDirect.Id);

        var manager = new AuthorizationManager(
            _context,
            new MemoryCache(new MemoryCacheOptions()),
            CreateUserManager());

        var result = await manager.GetEffectivePermissionGroupsAsync(
            user.Id);

        Assert.True(result.Success, result.Message);

        var byKey = result.Data!
            .ToDictionary(x => x.Key, x => x.Source);

        Assert.Equal(3, result.Data!.Count);
        Assert.Equal(
            EffectivePermissionGroupSource.Direct,
            byKey[SuperAdminKeys.Group]);
        Assert.Equal(
            EffectivePermissionGroupSource.RoleDerived,
            byKey[SuperAdminKeys.PromoterGroup]);
        Assert.Equal(
            EffectivePermissionGroupSource.RoleDerived,
            byKey["Finance"]);
    }

    // ---------------------------------------------------------------
    // Failed operations never touch the cache; successful ones clear
    // exactly once after commit.
    // ---------------------------------------------------------------

    [Fact]
    public async Task FailedOperation_DoesNotClearCache_SuccessClearsOnce()
    {
        var group = SeedPermissionGroup("Finance");
        var role = SeedRole("Accountant");
        LinkRoleToGroup(role.Id, group.Id);

        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);

        var (actor, _) = SeedSuperAdminActor();
        var audit = new RecordingAuditService();
        var authorization = new RecordingAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserPermissionGroup.AssignUsers);

        var service = CreateUserPermissionService(
            new FakeCurrentUser { UserId = actor.Id },
            authorization,
            audit);

        var failed = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = target.Id,
                PermissionGroupKeys = ["Finance"],
            });

        Assert.False(failed.Success);
        Assert.Empty(authorization.UserCacheClears);

        var ok = await service.AddPermissionGroupsAsync(
            new AddUserPermissionGroupsDto
            {
                UserId = actor.Id,
                PermissionGroupKeys = ["Finance"],
            });

        // Actor does not hold "Finance" directly and the group is not
        // inherited by the actor, so the add succeeds.
        Assert.True(ok.Success, ok.Message);
        Assert.Single(authorization.UserCacheClears);
        Assert.Equal(actor.Id, authorization.UserCacheClears[0]);
    }
}
