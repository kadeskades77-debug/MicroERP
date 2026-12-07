using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Roles.DTOs;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using MicroERP.Persistence.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P4 Role-only SuperAdmin identity:
//  - R1/R2: SuperAdminResolver resolves identity ONLY through the
//    SuperAdmin Role; legacy group membership and capability-only
//    holders are never SuperAdmins, while portal capabilities stay
//    available to their holders;
//  - S1: PermissionSeeder never creates legacy SuperAdmin group
//    memberships for SuperAdmin Role holders (and never removes
//    pre-existing legacy rows);
//  - B1: the ordinary service-level SuperAdmin bypass is Role-backed
//    only - a legacy group-only actor gets no ownership bypass.
// InMemory harness mirrors SuperAdminRoleGroupLinkTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class SuperAdminRoleOnlyIdentityTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public SuperAdminRoleOnlyIdentityTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"p4-role-only-superadmin-{Guid.NewGuid()}")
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

    // ---------------------------------------------------------------
    // Fixtures.
    // ---------------------------------------------------------------

    private SuperAdminResolver CreateResolver() =>
        new(_context);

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

    private PermissionSeeder CreateSeeder() =>
        new(_context, CreateRoleManager());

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

    private PermissionGroup SeedGroup(string key, bool isSystem = false)
    {
        var group = new PermissionGroup
        {
            Key = key,
            Name = key,
            IsSystem = isSystem,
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

    private bool UserHasGroup(string userId, string groupKey) =>
        _context.UserPermissionAssignments.Any(x =>
            x.UserId == userId &&
            x.PermissionGroup.Key == groupKey);

    private bool UserHasRole(string userId, string roleName) =>
        _context.UserRoles.Any(x =>
            x.UserId == userId &&
            _context.Roles.Any(r =>
                r.Id == x.RoleId &&
                r.NormalizedName == roleName.ToUpperInvariant()));

    private bool HasSuperAdminRoleLink(string groupKey)
    {
        var superAdminRole = _context.Roles.Single(r =>
            r.NormalizedName ==
            SuperAdminKeys.Role.ToUpperInvariant());

        return _context.RolePermissionGroups.Any(x =>
            x.RoleId == superAdminRole.Id &&
            x.PermissionGroup.Key == groupKey);
    }

    // ---------------------------------------------------------------
    // R1: Role-only identity.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Resolver_RoleHolder_IsSuperAdmin()
    {
        var role = SeedRole(SuperAdminKeys.Role);
        var user = SeedUser("role-holder");
        GrantRoleMembership(user.Id, role.Id);

        Assert.True(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.True(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    [Fact]
    public async Task Resolver_LegacyGroupMember_IsNotSuperAdmin()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedGroup(SuperAdminKeys.Group, isSystem: true);
        var user = SeedUser("group-only");
        AssignGroup(user.Id, group.Id);

        Assert.True(UserHasGroup(user.Id, SuperAdminKeys.Group));
        Assert.False(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.False(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    [Fact]
    public async Task Resolver_NeitherRoleNorGroup_IsNotSuperAdmin()
    {
        SeedRole(SuperAdminKeys.Role);
        SeedGroup(SuperAdminKeys.Group, isSystem: true);
        var user = SeedUser("plain-user");

        Assert.False(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.False(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    // ---------------------------------------------------------------
    // R2: capability-only holders are never SuperAdmins but keep the
    // portal access; ordinary capabilities grant neither.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Resolver_PromoteHolder_IsNotSuperAdminButHasPortalAccess()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedGroup("Test.Promote");
        var permission = SeedPermission(SuperAdminPermissions.Promote);
        LinkGroupPermission(group.Id, permission.Id);

        var user = SeedUser("promote-holder");
        AssignGroup(user.Id, group.Id);

        Assert.False(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.True(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    [Fact]
    public async Task Resolver_ManagePromotersHolder_IsNotSuperAdminButHasPortalAccess()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedGroup("Test.ManagePromoters");
        var permission =
            SeedPermission(SuperAdminPermissions.ManagePromoters);
        LinkGroupPermission(group.Id, permission.Id);

        var user = SeedUser("managers-holder");
        AssignGroup(user.Id, group.Id);

        Assert.False(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.True(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    [Fact]
    public async Task Resolver_OrdinaryPermissionHolder_HasNeitherIdentityNorPortal()
    {
        SeedRole(SuperAdminKeys.Role);
        var group = SeedGroup("HR");
        var permission = SeedPermission("HR.Employee.View");
        LinkGroupPermission(group.Id, permission.Id);

        var user = SeedUser("ordinary-holder");
        AssignGroup(user.Id, group.Id);

        Assert.False(await CreateResolver().IsSuperAdminAsync(user.Id));
        Assert.False(
            await CreateResolver().HasPortalAccessAsync(user.Id));
    }

    // ---------------------------------------------------------------
    // S1: the seeder never creates legacy SuperAdmin group memberships
    // for SuperAdmin Role holders, never removes pre-existing legacy
    // rows, and the P3 ordinary-group -> Role link still runs.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_SuperAdminRoleHolders_GetNoLegacyGroupMembership()
    {
        var superAdminRole = SeedRole(SuperAdminKeys.Role);
        SeedGroup(SuperAdminKeys.Group, isSystem: true);
        SeedGroup("HR");

        // A fresh SuperAdmin Role holder (as promoted by P4).
        var roleHolder = SeedUser("sa-role-holder");
        GrantRoleMembership(roleHolder.Id, superAdminRole.Id);

        // A pre-existing legacy group membership that must survive.
        var legacyMember = SeedUser("legacy-member");
        AssignGroup(
            legacyMember.Id,
            _context.PermissionGroups
                .Single(x => x.Key == SuperAdminKeys.Group)
                .Id);

        await CreateSeeder().SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            Array.Empty<IMultiPermissionDefinitionProvider>());

        // Item 11: no legacy membership was created for the Role holder.
        Assert.False(UserHasGroup(roleHolder.Id, SuperAdminKeys.Group));

        // Existing legacy memberships are preserved, not deleted.
        Assert.True(UserHasGroup(legacyMember.Id, SuperAdminKeys.Group));

        // P3 ordinary-group linking still runs (verified here as part
        // of the seeder flow, not by rerunning the P3 suite).
        Assert.True(HasSuperAdminRoleLink("HR"));
        Assert.False(HasSuperAdminRoleLink(SuperAdminKeys.Group));
    }

    // ---------------------------------------------------------------
    // B1: group-only actor gets no service-level ownership bypass
    // (item 7 - the Role-backed bypass - is covered by
    // UserRoleAssignmentAuthorizationTests.Assign_SuperAdminWithPermissionWithoutOwnership_Succeeds).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_GroupOnlyActor_GetsNoSuperAdminOwnershipBypass()
    {
        SeedRole(SuperAdminKeys.Role);
        var operatorRole = SeedRole("Operator");
        var legacyGroup = SeedGroup(SuperAdminKeys.Group, isSystem: true);

        var actor = SeedUser("group-only-actor");
        AssignGroup(actor.Id, legacyGroup.Id);

        var target = SeedUser("target");

        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);

        var audit = new RecordingAuditService();

        var service = new UserRoleService(
            CreateUserManager(),
            CreateRoleManager(),
            authorization,
            audit,
            _context,
            new FakeCurrentUser { UserId = actor.Id },
            CreateResolver());

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [operatorRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "personally hold",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }
}
