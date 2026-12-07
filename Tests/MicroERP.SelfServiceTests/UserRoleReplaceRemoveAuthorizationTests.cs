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
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// UGR-3B service-level authorization consistency for ReplaceRolesAsync
// and RemoveRolesAsync:
//  - EVERY actor (SuperAdmin included) must hold the operation
//    permission (RolePermission.UserRole.ReplaceRole / .Delete).
//  - SuperAdmin bypasses ONLY the exact-role ownership requirement
//    for ordinary roles.
//  - Ordinary actors must BOTH hold the operation permission
//    personally hold every affected role.
//  - Neither ordinary nor SuperAdmin flows can remove the protected
//    SuperAdmin or SuperAdminPromoter roles; the last-holder
//    safeguard stays effective as defense in depth.
// InMemory harness mirrors UserRoleAssignmentAuthorizationTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class UserRoleReplaceRemoveAuthorizationTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public UserRoleReplaceRemoveAuthorizationTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"user-role-replace-remove-auth-{Guid.NewGuid()}")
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

    private UserRoleService CreateService(
        FakeCurrentUser currentUser,
        StubAuthorizationManager authorization,
        RecordingAuditService audit) =>
        new(
            CreateUserManager(),
            CreateRoleManager(),
            authorization,
            audit,
            _context,
            currentUser,
            new SuperAdminResolver(_context));

    private ApplicationRole SeedRole(string name, bool isSystem = false)
    {
        var role = new ApplicationRole
        {
            Id = $"role-{name}-{Guid.NewGuid()}",
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            IsSystem = isSystem,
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

    private bool UserHasRole(string userId, string roleName) =>
        _context.UserRoles.Any(x =>
            x.UserId == userId &&
            _context.Roles.Any(r =>
                r.Id == x.RoleId &&
                r.NormalizedName == roleName.ToUpperInvariant()));

    private static StubAuthorizationManager WithReplacePermission()
    {
        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.Replace);
        return authorization;
    }

    private static StubAuthorizationManager WithDeletePermission()
    {
        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.Delete);
        return authorization;
    }

    // ---------------------------------------------------------------
    // Replace: ordinary actors.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Replace_OrdinaryActorWithPermissionAndOwnership_Succeeds()
    {
        var role = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [role.Id],
            });

        Assert.True(result.Success, result.Message);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Contains(AuditActions.ReplaceRole, audit.Actions);
    }

    [Fact]
    public async Task Replace_OrdinaryActorWithPermissionWithoutOwnership_IsDenied()
    {
        SeedRole("Operator");
        var actor = SeedUser("actor");
        var target = SeedUser("target");
        var role = _context.Roles.Single(x => x.Name == "Operator");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [role.Id],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "personally hold",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_OrdinaryActorWithOwnershipWithoutPermission_IsDenied()
    {
        var role = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [role.Id],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_OrdinaryActorRemovingSuperAdminRole_IsDenied()
    {
        var superAdminRole = SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, operatorRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, superAdminRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [operatorRole.Id],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // Replace: SuperAdmin actor — no operation permission, no
    // ownership restriction for ordinary roles.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Replace_SuperAdminWithoutPermission_IsDenied()
    {
        // UGR-3B F-02: the operation permission is enforced for EVERY
        // actor; the SuperAdmin bypass covers ownership only.
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [operatorRole.Id],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_SuperAdminWithPermissionWithoutOwnership_Succeeds()
    {
        // UGR-3B: the ownership bypass still works for ordinary roles
        // once the operation permission is held.
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [operatorRole.Id],
            });

        Assert.True(result.Success, result.Message);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.False(UserHasRole(actor.Id, "Operator"));
        Assert.Contains(AuditActions.ReplaceRole, audit.Actions);
    }

    [Fact]
    public async Task Replace_SuperAdminRemovingSuperAdminRole_IsDenied()
    {
        // UGR-3B F-01: the SuperAdmin ownership bypass must never
        // bypass a protected-role restriction on Replace.
        var superAdminRole = SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, superAdminRole.Id);
        GrantRoleMembership(target.Id, operatorRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [operatorRole.Id],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_EmptyRoleIds_IsRejectedWithoutMutation()
    {
        // UGR-3B F-05: an empty payload is rejected up front and can
        // never be interpreted as "strip every role".
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, operatorRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, operatorRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithReplacePermission(),
            audit);

        var result = await service.ReplaceRolesAsync(
            new UpdateUserRolesDto
            {
                UserId = target.Id,
                RoleIds = [],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "At least one role is required",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // Remove: ordinary actors.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_OrdinaryActorWithPermissionAndOwnership_Succeeds()
    {
        var role = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Contains(AuditActions.DeleteUserRole, audit.Actions);
    }

    [Fact]
    public async Task Remove_OrdinaryActorWithPermissionWithoutOwnership_IsDenied()
    {
        SeedRole("Operator");
        var actor = SeedUser("actor");
        var target = SeedUser("target");
        var role = _context.Roles.Single(x => x.Name == "Operator");
        GrantRoleMembership(target.Id, role.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "personally hold",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Remove_OrdinaryActorWithOwnershipWithoutPermission_IsDenied()
    {
        var role = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, role.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Remove_OrdinaryActorRemovingSuperAdminRole_IsDenied()
    {
        var superAdminRole = SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, operatorRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, superAdminRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [superAdminRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // Remove: SuperAdmin actor + preserved portal/last-holder guards.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Remove_SuperAdminWithoutPermission_IsDenied()
    {
        // UGR-3B F-02: the operation permission is enforced for EVERY
        // actor; the SuperAdmin bypass covers ownership only.
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, operatorRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [operatorRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Remove_SuperAdminWithPermissionWithoutOwnership_Succeeds()
    {
        // UGR-3B: the ownership bypass still works for ordinary roles
        // once the operation permission is held.
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var operatorRole = SeedRole("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, operatorRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [operatorRole.Id] });

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Contains(AuditActions.DeleteUserRole, audit.Actions);
    }

    [Fact]
    public async Task Remove_SuperAdminRemovingSuperAdminRole_IsDenied()
    {
        // UGR-3B F-01: the SuperAdmin ownership bypass must never
        // bypass a protected-role restriction on Remove. Two holders
        // exist, so only the protected-role guard can reject this.
        var superAdminRole = SeedRole(SuperAdminKeys.Role, isSystem: true);
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, superAdminRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithDeletePermission(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [superAdminRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Remove_PromoterRole_IsDeniedEvenForSuperAdmin()
    {
        SeedRole(SuperAdminKeys.Role, isSystem: true);
        var promoterRole = SeedRole(
            SuperAdminKeys.PromoterRole,
            isSystem: true);
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        GrantRoleMembership(target.Id, promoterRole.Id);
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.RemoveRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [promoterRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(target.Id, SuperAdminKeys.PromoterRole));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Remove_SuperAdminFromLastSuperAdminHolder_IsDenied()
    {
        // Role-only identity: the actor is a SuperAdmin through the
        // SuperAdmin Role, acting on themselves as the only holder of
        // the SuperAdmin role. UGR-3B F-01: the protected-role guard
        // now rejects SuperAdmin-role revocation for EVERY actor
        // before the last-holder safeguard is even evaluated; the
        // last-holder safeguard itself is preserved in the service as
        // defense in depth.
        var superAdminRole = SeedRole(SuperAdminKeys.Role, isSystem: true);

        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, superAdminRole.Id);

        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.RemoveRolesAsync(
            actor.Id,
            new AssignUserRolesDto { RoleIds = [superAdminRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(UserHasRole(actor.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }
}
