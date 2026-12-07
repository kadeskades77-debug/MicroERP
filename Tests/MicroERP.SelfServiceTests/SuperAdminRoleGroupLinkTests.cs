using MicroERP.Application.Authorization;
using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.PermissionGroups.DTOs;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.DTOs;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Services;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using MicroERP.Persistence.Authorization;
using MicroERP.Persistence.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P3 automatic SuperAdmin Role -> PermissionGroup linking:
//  - S1: PermissionSeeder backfills EVERY active ordinary group onto the
//    SuperAdmin Role at startup (idempotent, DB + ChangeTracker checks,
//    existing links preserved).
//  - S2: protected groups (SuperAdminKeys.IsProtectedGroupKey) are never
//    linked to the SuperAdmin Role by the seeder.
//  - S3: soft-deleted provider groups restored in the same seed cycle are
//    linked in that same cycle.
//  - C1: PermissionGroupService.CreateAsync links each newly created
//    ordinary group inside the same transaction, rejects protected keys
//    (P2 guard), and reports the linked role in the audit payload.
//  - X1: cache invalidation runs strictly AFTER commit and covers direct
//    assignees PLUS role-inherited users (and SuperAdmin Role holders).
// InMemory harness mirrors ProtectedGroupAndRoleManagementGuardTests
// (no application start, no migrations, no shared MicroERP database).
public sealed class SuperAdminRoleGroupLinkTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public SuperAdminRoleGroupLinkTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"p3-superadmin-role-group-link-{Guid.NewGuid()}")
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

    // Records every user id whose permission cache was cleared so the
    // tests can assert exactly WHO was invalidated (and that failures
    // invalidate nobody).
    private sealed class RecordingAuthorizationManager
        : IAuthorizationManager
    {
        public List<string> ClearedUserIds { get; } = [];

        public List<string> Permissions { get; } = [];

        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId) =>
            Task.FromResult<IReadOnlyList<string>>(
                Permissions);

        public Task ClearUserPermissionsCacheAsync(string userId)
        {
            ClearedUserIds.Add(userId);
            return Task.CompletedTask;
        }

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds)
        {
            ClearedUserIds.AddRange(userIds);
            return Task.CompletedTask;
        }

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

    private sealed class CapturingAuditService : IAuditService
    {
        public List<string> Actions { get; } = [];

        public List<object?> NewValues { get; } = [];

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
            NewValues.Add(newValues);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeGroupProvider
        : IPermissionDefinitionProvider
    {
        private readonly PermissionGroupDefinition _group;

        public FakeGroupProvider(PermissionGroupDefinition group) =>
            _group = group;

        public PermissionGroupDefinition Group => _group;

        public IEnumerable<PermissionDefinition> GetPermissions() =>
            Array.Empty<PermissionDefinition>();
    }

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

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

    private FakeCurrentUser _currentUser = new();

    private PermissionGroupService CreateService(
        CapturingAuditService audit,
        RecordingAuthorizationManager authz)
    {
        _currentUser = new FakeCurrentUser { UserId = "actor" };

        return new PermissionGroupService(
            _context,
            authz,
            audit,
            new PermissionGroupQueries(_context),
            _currentUser,
            new SuperAdminResolver(_context),
            CreateUserManager());
    }

    private RolePermissionGroupService CreateRoleLinkService(
        CapturingAuditService audit,
        RecordingAuthorizationManager authz) =>
        new(
            _context,
            CreateRoleManager(),
            audit,
            authz);

    private PermissionSeeder CreateSeeder() =>
        new(_context, CreateRoleManager());

    private ApplicationRole SeedRole(
        string name,
        bool isSystem = false)
    {
        var role = new ApplicationRole
        {
            Id = $"role-{Guid.NewGuid()}",
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            IsSystem = isSystem,
        };

        _context.Roles.Add(role);
        _context.SaveChanges();

        return role;
    }

    private PermissionGroup SeedGroup(
        string key,
        bool isDeleted = false)
    {
        var group = new PermissionGroup
        {
            Key = key,
            Name = key,
            // Ordinary by default so the service-level system-group
            // bypass never interferes with the P3 assertions.
            IsSystem = false,
            IsDeleted = isDeleted,
            IsActive = !isDeleted,
        };

        _context.PermissionGroups.Add(group);
        _context.SaveChanges();

        return group;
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

    private void GrantRole(string userId, string roleId)
    {
        _context.UserRoles.Add(
            new IdentityUserRole<string>
            {
                UserId = userId,
                RoleId = roleId,
            });
        _context.SaveChanges();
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

    private void LinkRole(string roleId, int groupId)
    {
        _context.RolePermissionGroups.Add(
            new RolePermissionGroup
            {
                RoleId = roleId,
                PermissionGroupId = groupId,
            });
        _context.SaveChanges();
    }

    private string SuperAdminRoleId =>
        _context.Roles
            .Single(x =>
                x.NormalizedName ==
                SuperAdminKeys.Role.ToUpperInvariant())
            .Id;

    private bool HasSuperAdminRoleLink(string groupKey) =>
        _context.RolePermissionGroups.Any(x =>
            x.RoleId == SuperAdminRoleId &&
            x.PermissionGroup.Key == groupKey);

    private int SuperAdminRoleLinkCount(string groupKey) =>
        _context.RolePermissionGroups.Count(x =>
            x.RoleId == SuperAdminRoleId &&
            x.PermissionGroup.Key == groupKey);

    private bool HasRoleLink(string roleId, int groupId) =>
        _context.RolePermissionGroups.Any(x =>
            x.RoleId == roleId &&
            x.PermissionGroupId == groupId);

    private static IEnumerable<string> LinkedRolesOf(object? payload) =>
        payload?.GetType()
            .GetProperty("LinkedRoles")
            ?.GetValue(payload) as IEnumerable<string>
        ?? [];

    // ---------------------------------------------------------------
    // S1: seeder backfill - ordinary groups linked to the SuperAdmin
    // Role; protected groups excluded.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_OrdinaryGroups_AreLinkedToSuperAdminRole()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedGroup("HR");
        SeedGroup("Finance");

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        Assert.True(HasSuperAdminRoleLink("HR"));
        Assert.True(HasSuperAdminRoleLink("Finance"));

        // The generic SuperAdmin group is protected: never linked here.
        Assert.False(HasSuperAdminRoleLink(SuperAdminKeys.Group));
    }

    [Fact]
    public async Task Seed_ProtectedGroups_AreNeverLinkedToSuperAdminRole()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedGroup(SuperAdminKeys.Group);
        SeedGroup(SuperAdminKeys.PromoterGroup);
        SeedGroup(SuperAdminKeys.PromotionManagersGroup);

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        foreach (var key in SuperAdminKeys.ProtectedGroupKeys)
        {
            Assert.False(
                HasSuperAdminRoleLink(key),
                $"Protected group '{key}' must not be linked to the SuperAdmin Role.");
        }
    }

    // ---------------------------------------------------------------
    // S1: idempotency + preservation of existing links.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_IsIdempotent_RunsTwiceWithoutDuplicateLinks()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedGroup("HR");

        var seeder = CreateSeeder();
        await seeder.SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        Assert.Equal(1, SuperAdminRoleLinkCount("HR"));

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        Assert.Equal(1, SuperAdminRoleLinkCount("HR"));
    }

    [Fact]
    public async Task Seed_PreservesExistingRoleLinks()
    {
        var superAdminRole =
            SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");

        var ordinary = SeedGroup("HR");
        var finance = SeedGroup("Finance");

        // Unrelated role -> group link must survive the backfill.
        LinkRole(operatorRole.Id, ordinary.Id);

        // Pre-existing SuperAdmin link must not be duplicated.
        LinkRole(superAdminRole.Id, finance.Id);

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        Assert.True(HasRoleLink(operatorRole.Id, ordinary.Id));
        Assert.Equal(1, SuperAdminRoleLinkCount("Finance"));

        // Missing link is backfilled.
        Assert.Equal(1, SuperAdminRoleLinkCount("HR"));
    }

    // ---------------------------------------------------------------
    // S3: soft-deleted provider group restored and linked in the SAME
    // startup seed cycle.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_SoftDeletedProviderGroup_IsRestoredAndLinkedInSameCycle()
    {
        const string key = "HR.Restorable";

        SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedGroup(key, isDeleted: true);

        var provider = new FakeGroupProvider(
            new PermissionGroupDefinition(
                key,
                "Restorable",
                isSystem: false));

        await CreateSeeder().SeedAsync(
            new IPermissionDefinitionProvider[] { provider },
            Array.Empty<IMultiPermissionDefinitionProvider>());

        var reloaded =
            _context.PermissionGroups.Single(x => x.Key == key);

        Assert.False(reloaded.IsDeleted);
        Assert.True(reloaded.IsActive);
        Assert.True(HasSuperAdminRoleLink(key));
    }

    // ---------------------------------------------------------------
    // Duplicate-link safety: a link that already exists in the change
    // tracker (uncommitted race) is never added a second time.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_PendingDuplicateLink_IsNotDuplicated()
    {
        var superAdminRole =
            SeedRole(SuperAdminKeys.Role, isSystem: true);
        var group = SeedGroup("HR");

        // Simulate a concurrent creator: the link row exists in the
        // change tracker but not yet in the store.
        _context.RolePermissionGroups.Add(
            new RolePermissionGroup
            {
                RoleId = superAdminRole.Id,
                PermissionGroupId = group.Id,
            });

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        Assert.Equal(1, SuperAdminRoleLinkCount("HR"));
    }

    // ---------------------------------------------------------------
    // C1: CreateAsync auto-links, audits the linked role, and rejects
    // protected keys (P2 guard regression).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Create_OrdinaryGroup_AutoLinksSuperAdminRole_AndAuditsLinkedRole()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var result = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Test Group",
                Key = "Test.Group",
            });

        Assert.True(result.Success);
        Assert.True(HasSuperAdminRoleLink("Test.Group"));

        Assert.Contains(AuditActions.Create, audit.Actions);
        Assert.Contains(
            SuperAdminKeys.Role,
            LinkedRolesOf(audit.NewValues.SingleOrDefault()));
    }

    [Fact]
    public async Task Create_ProtectedKeys_AreRejected_WithoutGroupLinkOrAudit()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var index = 0;

        foreach (var key in SuperAdminKeys.ProtectedGroupKeys)
        {
            index++;

            var result = await service.CreateAsync(
                new CreatePermissionGroupDto
                {
                    Name = $"Protected {index}",
                    Key = key,
                });

            Assert.False(result.Success);
            Assert.Contains(
                "SuperAdmin portal",
                result.Message,
                StringComparison.OrdinalIgnoreCase);
            Assert.False(_context.PermissionGroups.Any(x =>
                x.Key == key));
        }

        Assert.Empty(audit.Actions);
        Assert.Empty(authz.ClearedUserIds);
    }

    [Fact]
    public async Task Create_DuplicateKey_Fails_WithoutDuplicateLink()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var first = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Duplicate Group",
                Key = "Dup.Group",
            });

        Assert.True(first.Success);
        Assert.Equal(1, SuperAdminRoleLinkCount("Dup.Group"));

        var second = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Duplicate Group",
                Key = "Dup.Group",
            });

        Assert.False(second.Success);
        Assert.Single(_context.PermissionGroups.Where(x =>
            x.Key == "Dup.Group"));
        Assert.Equal(1, SuperAdminRoleLinkCount("Dup.Group"));
    }

    // ---------------------------------------------------------------
    // X1: cache invalidation AFTER commit - SuperAdmin Role holders on
    // create, direct + role-inherited users on permission changes, and
    // nobody at all on a failed transaction.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Create_InvalidatesSuperAdminRoleUsersCache()
    {
        var superAdminRole =
            SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedUser("sa-user");
        GrantRole("sa-user", superAdminRole.Id);
        SeedUser("bystander");

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var result = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Cache Group",
                Key = "Cache.Group",
            });

        Assert.True(result.Success);
        Assert.Contains("sa-user", authz.ClearedUserIds);
        Assert.DoesNotContain("bystander", authz.ClearedUserIds);
    }

    [Fact]
    public async Task Create_Failure_DoesNotInvalidateAnyCache()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        SeedGroup("Existing.Group");
        SeedUser("sa-user");
        GrantRole("sa-user", SuperAdminRoleId);
        SeedUser("bystander");

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var result = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Existing Group",
                Key = "Existing.Group",
            });

        Assert.False(result.Success);
        Assert.Empty(authz.ClearedUserIds);
    }

    [Fact]
    public async Task AddPermissions_InvalidatesDirectAndRoleInheritedUsers()
    {
        var superAdminRole =
            SeedRole(SuperAdminKeys.Role, isSystem: true);

        SeedUser("sa-user");
        GrantRole("sa-user", superAdminRole.Id);

        var group = SeedGroup("HR");
        LinkRole(superAdminRole.Id, group.Id);

        SeedUser("direct-user");
        AssignGroup("direct-user", group.Id);
        SeedUser("bystander");

        var permission = SeedPermission("HR.Employee.View");

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var result = await service.AddPermissionsToGroupAsync(
            group.Id,
            new AddPermissionsToGroupDto
            {
                PermissionKeys = [permission.Key],
            });

        Assert.True(result.Success);

        // Role-inherited (SuperAdmin Role holder) AND direct assignee
        // are both invalidated; unrelated users are not.
        Assert.Contains("sa-user", authz.ClearedUserIds);
        Assert.Contains("direct-user", authz.ClearedUserIds);
        Assert.DoesNotContain("bystander", authz.ClearedUserIds);
    }

    // ---------------------------------------------------------------
    // Regression: P2 protected-group and protected-role-link guards
    // still hold after the P3 linking/invalidation changes.
    // ---------------------------------------------------------------

    [Fact]
    public async Task AddPermissions_ProtectedGroup_StillDenied_WithoutInvalidation()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);

        var group = SeedGroup(SuperAdminKeys.Group, isDeleted: false);
        var permission = SeedPermission("HR.Employee.View");

        _context.PermissionGroupPermissions.Add(
            new PermissionGroupPermission
            {
                PermissionGroupId = group.Id,
                PermissionId = permission.Id,
            });
        _context.SaveChanges();

        SeedUser("sa-user");
        GrantRole("sa-user", SuperAdminRoleId);

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateService(audit, authz);

        var result = await service.AddPermissionsToGroupAsync(
            group.Id,
            new AddPermissionsToGroupDto
            {
                PermissionKeys = [permission.Key],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Empty(audit.Actions);
        Assert.Empty(authz.ClearedUserIds);
    }

    [Fact]
    public async Task RolePermissionGroups_AddToProtectedRole_StillDenied()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var group = SeedGroup("HR");

        var audit = new CapturingAuditService();
        var authz = new RecordingAuthorizationManager();
        var service = CreateRoleLinkService(audit, authz);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = SuperAdminRoleId,
                PermissionGroupKeys = [group.Key],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            0,
            _context.RolePermissionGroups.Count(x =>
                x.RoleId == SuperAdminRoleId));
        Assert.Empty(audit.Actions);
    }
}
