using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.Interfaces;
using MicroERP.Domain.Audit;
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

// SuperAdminPromotionService rules: N1 no self-promotion, A4 audited
// self-grant of the promoter role, last-ManagePromoters-holder guard
// inside the mutation transaction, promote assigns the SuperAdmin Role
// ONLY (P4: never the legacy SuperAdmin group). InMemory runs the
// service's transactions with TransactionIgnoredWarning ignored (same
// pattern as the carry-forward harness): SaveChanges is only reached on
// success paths, so failure paths leave no state behind.
public sealed class SuperAdminPromotionServiceTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public SuperAdminPromotionServiceTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"superadmin-promotion-{Guid.NewGuid()}")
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
            Actions.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class NoopAuthorizationManager
        : IAuthorizationManager
    {
        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<Result<List<EffectivePermissionDto>>>
            GetEffectivePermissionsDetailsAsync(
                string userId,
                CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<List<EffectivePermissionDto>>.Succeeded([]));

        public Task ClearUserPermissionsCacheAsync(string userId) =>
            Task.CompletedTask;

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds) =>
            Task.CompletedTask;

        public Task ClearRoleUsersPermissionsCacheAsync(
            string roleId,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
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

    private SuperAdminPromotionService CreateService(
        FakeCurrentUser currentUser,
        RecordingAuditService audit) =>
        new(
            _context,
            currentUser,
            CreateUserManager(),
            audit,
            new NoopAuthorizationManager());

    private PermissionGroup SeedGroup(string key)
    {
        var group = new PermissionGroup
        {
            Key = key,
            Name = key,
            IsSystem = true,
        };

        _context.PermissionGroups.Add(group);
        _context.SaveChanges();

        return group;
    }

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

    private ApplicationUser SeedUser(
        string id,
        string fullName,
        bool isActive = true)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = id,
            FullName = fullName,
            Email = $"{id}@test.local",
            IsActive = isActive,
        };

        _context.Users.Add(user);
        _context.SaveChanges();

        return user;
    }

    private void AssignGroup(string userId, int groupId)
    {
        _context.UserPermissionAssignments.Add(
            new UserPermissionAssignment
            {
                UserId = userId,
                PermissionGroupId = groupId,
            });
        _context.SaveChanges();
    }

    private Permission SeedPermission(string key)
    {
        var permission = new Permission
        {
            Key = key,
            Name = key,
        };

        _context.Permissions.Add(permission);
        _context.SaveChanges();

        return permission;
    }

    private void LinkGroupPermission(int groupId, int permissionId)
    {
        _context.PermissionGroupPermissions.Add(
            new PermissionGroupPermission
            {
                PermissionGroupId = groupId,
                PermissionId = permissionId,
            });
        _context.SaveChanges();
    }

    private bool UserHasRole(string userId, string roleName) =>
        _context.UserRoles.Any(x =>
            x.UserId == userId &&
            _context.Roles.Any(r =>
                r.Id == x.RoleId &&
                r.NormalizedName == roleName.ToUpperInvariant()));

    private bool UserHoldsPermission(
        string userId,
        string permissionKey) =>
        _context.UserPermissionAssignments.Any(x =>
            x.UserId == userId &&
            x.PermissionGroup.PermissionGroupPermissions.Any(gp =>
                gp.Permission.Key == permissionKey));

    private bool UserHasGroup(string userId, string groupKey) =>
        _context.UserPermissionAssignments.Any(x =>
            x.UserId == userId &&
            x.PermissionGroup.Key == groupKey);

    private void SeedStandardGroupsAndRoles()
    {
        SeedGroup(SuperAdminKeys.Group);
        SeedGroup(SuperAdminKeys.PromoterGroup);
        SeedGroup(SuperAdminKeys.PromotionManagersGroup);
        SeedRole(SuperAdminKeys.Role);
        SeedRole(SuperAdminKeys.PromoterRole);
    }

    // ---------------------------------------------------------------
    // N1: a Promote holder must not promote themselves.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Promote_SelfPromotion_IsRejectedWithoutAnyMutation()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.PromoteToSuperAdminAsync(actor.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "cannot promote yourself",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        Assert.False(UserHasRole(actor.Id, SuperAdminKeys.Role));
        Assert.False(UserHasGroup(actor.Id, SuperAdminKeys.Group));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // P6.2: N1 for a genuine SuperAdmin.Promote holder. The capability
    // gate itself is the controller policy (P6.1); at the service
    // boundary the holder's self-promotion is still rejected with zero
    // mutation.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Promote_SelfPromotion_ByPromoteHolder_IsRejectedWithoutAnyMutation()
    {
        SeedStandardGroupsAndRoles();

        // 1. The acting user is authenticated and active.
        var actor = SeedUser("promote-holder", "Promote Holder");
        Assert.True(actor.IsActive);
        var currentUser = new FakeCurrentUser { UserId = actor.Id };
        Assert.True(currentUser.IsAuthenticated);

        // 2. The acting user holds SuperAdmin.Promote.
        var capabilityGroup = SeedGroup("Test.Promote");
        var promotePermission =
            SeedPermission(SuperAdminPermissions.Promote);
        LinkGroupPermission(capabilityGroup.Id, promotePermission.Id);
        AssignGroup(actor.Id, capabilityGroup.Id);
        Assert.True(
            UserHoldsPermission(
                actor.Id,
                SuperAdminPermissions.Promote));

        // 3. The acting user does NOT hold the SuperAdmin Role.
        Assert.False(UserHasRole(actor.Id, SuperAdminKeys.Role));

        var audit = new RecordingAuditService();
        var service = CreateService(currentUser, audit);

        // 4. The acting user targets their own user ID.
        var result = await service.PromoteToSuperAdminAsync(actor.Id);

        // 5. The promotion is rejected per the N1 rule.
        Assert.False(result.Success);
        Assert.Contains(
            "cannot promote yourself",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        // 6. No SuperAdmin Role is assigned.
        Assert.False(UserHasRole(actor.Id, SuperAdminKeys.Role));

        // 7. No successful promotion audit record is written.
        Assert.Empty(audit.Actions);

        // 8. No promotion-related state is mutated.
        Assert.False(UserHasGroup(actor.Id, SuperAdminKeys.Group));
        Assert.True(
            UserHoldsPermission(
                actor.Id,
                SuperAdminPermissions.Promote));
    }

    // ---------------------------------------------------------------
    // Promote another user: SuperAdmin Role ONLY (P4) + Promote audit,
    // atomically. The legacy SuperAdmin group is never assigned.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Promote_AnotherUser_AppliesRoleAndAudit_WithoutLegacyGroup()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var target = SeedUser("target", "Target");
        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.PromoteToSuperAdminAsync(target.Id);

        Assert.True(result.Success, result.Message);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.False(UserHasGroup(target.Id, SuperAdminKeys.Group));
        Assert.Contains(AuditActions.Promote, audit.Actions);
    }

    [Fact]
    public async Task Promote_UserAlreadySuperAdmin_Fails()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var target = SeedUser("target", "Target");
        var superAdminRole = _context.Roles.Single(x =>
            x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        _context.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = target.Id,
            RoleId = superAdminRole.Id,
        });
        _context.SaveChanges();

        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.PromoteToSuperAdminAsync(target.Id);

        Assert.False(result.Success);
        Assert.Contains("already", result.Message);
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Promote_InactiveTarget_Fails()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var target = SeedUser("target", "Target", isActive: false);

        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.PromoteToSuperAdminAsync(target.Id);

        Assert.False(result.Success);
        Assert.False(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // A4: a ManagePromoters holder may self-grant Promote (audited).
    // ---------------------------------------------------------------

    [Fact]
    public async Task GrantPromoter_SelfGrant_SucceedsAndIsAudited()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.GrantPromoterAsync(actor.Id);

        Assert.True(result.Success, result.Message);
        Assert.True(
            UserHasRole(actor.Id, SuperAdminKeys.PromoterRole));
        Assert.Contains(AuditActions.AssignRole, audit.Actions);
    }

    [Fact]
    public async Task RevokePromoter_RemovesRoleAndIsAudited()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("actor", "Actor");
        var promoterRole = _context.Roles.Single(x =>
            x.NormalizedName ==
            SuperAdminKeys.PromoterRole.ToUpperInvariant());
        _context.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = actor.Id,
            RoleId = promoterRole.Id,
        });
        _context.SaveChanges();

        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var result = await service.RevokePromoterAsync(actor.Id);

        Assert.True(result.Success, result.Message);
        Assert.False(
            UserHasRole(actor.Id, SuperAdminKeys.PromoterRole));
        Assert.Contains(AuditActions.DeleteUserRole, audit.Actions);
    }

    // ---------------------------------------------------------------
    // Last-Manager guard: the final ManagePromoters holder cannot be
    // revoked; earlier revokes of non-final holders succeed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task RevokePromotionManager_LastHolder_IsRejectedAndKeepsAssignment()
    {
        SeedStandardGroupsAndRoles();
        var managerGroup = _context.PermissionGroups.Single(x =>
            x.Key == SuperAdminKeys.PromotionManagersGroup);

        var actor = SeedUser("manager-1", "Manager One");
        var other = SeedUser("manager-2", "Manager Two");
        AssignGroup(actor.Id, managerGroup.Id);
        AssignGroup(other.Id, managerGroup.Id);

        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        // Revoking the non-final holder succeeds (one remains).
        var revokeOther = await service.RevokePromotionManagerAsync(
            other.Id);

        Assert.True(revokeOther.Success, revokeOther.Message);
        Assert.False(
            UserHasGroup(other.Id, SuperAdminKeys.PromotionManagersGroup));
        Assert.True(
            UserHasGroup(actor.Id, SuperAdminKeys.PromotionManagersGroup));

        // Revoking the final holder is rejected inside the guard.
        var revokeLast = await service.RevokePromotionManagerAsync(
            actor.Id);

        Assert.False(revokeLast.Success);
        Assert.Contains(
            "last SuperAdmin promotion manager",
            revokeLast.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(
            UserHasGroup(actor.Id, SuperAdminKeys.PromotionManagersGroup));

        // The rejected attempt wrote no audit entry.
        Assert.Single(audit.Actions);
        Assert.Contains(AuditActions.Delete, audit.Actions);
    }

    [Fact]
    public async Task GrantPromotionManager_AfterGrant_FlagIsVisibleInUserList()
    {
        SeedStandardGroupsAndRoles();
        var actor = SeedUser("manager-1", "Manager One");
        var target = SeedUser("target", "Target");

        var audit = new RecordingAuditService();
        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            audit);

        var grant = await service.GrantPromotionManagerAsync(target.Id);

        Assert.True(grant.Success, grant.Message);
        Assert.Contains(
            AuditActions.AssignPermissionGroup,
            audit.Actions);

        var list = await service.GetUsersAsync();

        Assert.True(list.Success, list.Message);
        var targetRow = list.Data!.Single(x => x.Id == target.Id);
        Assert.True(targetRow.IsPromotionManager);
        Assert.False(targetRow.IsSuperAdmin);
        Assert.False(targetRow.IsPromoter);
    }
}
