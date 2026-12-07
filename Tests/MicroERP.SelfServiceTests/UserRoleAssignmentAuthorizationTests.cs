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

// E1 role-assignment authorization: AssignRolesAsync must require BOTH
// the assignment permission and direct AspNetUserRoles ownership of every
// requested role for ordinary actors; a SuperAdmin resolved through the
// shared ISuperAdminResolver bypasses only the ownership requirement; the
// portal-only protected-role guard stays effective. InMemory harness
// mirrors SuperAdminPromotionServiceTests (no application start, no
// migrations, no shared MicroERP database).
public sealed class UserRoleAssignmentAuthorizationTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public UserRoleAssignmentAuthorizationTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"user-role-assignment-auth-{Guid.NewGuid()}")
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

    private static StubAuthorizationManager WithAssignPermission()
    {
        var authorization = new StubAuthorizationManager();
        authorization.Permissions.Add(
            RolePermissionPermissions.UserRole.AssignUsers);
        return authorization;
    }

    // ---------------------------------------------------------------
    // 1. Ordinary actor WITH assignment permission AND direct
    //    ownership of the target role -> allowed.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_OrdinaryActorWithPermissionAndOwnership_Succeeds()
    {
        var role = SeedRole("HR Manager");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.True(result.Success, result.Message);
        Assert.True(UserHasRole(target.Id, "HR Manager"));
        Assert.Contains(AuditActions.AssignRole, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 2. Ordinary actor WITH assignment permission but WITHOUT
    //    direct ownership of the target role -> denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_OrdinaryActorWithPermissionWithoutOwnership_IsDenied()
    {
        SeedRole("HR Manager");
        var actor = SeedUser("actor");
        var target = SeedUser("target");
        var role = _context.Roles.Single(
            x => x.Name == "HR Manager");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "personally hold",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "HR Manager"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 3. Ordinary actor owning the target role but WITHOUT the
    //    assignment permission -> denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_OrdinaryActorWithOwnershipWithoutPermission_IsDenied()
    {
        var role = SeedRole("HR Manager");
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, role.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            new StubAuthorizationManager(),
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "HR Manager"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 4. SuperAdmin WITH assignment permission but WITHOUT owning
    //    an ordinary target role -> allowed (ownership bypass only).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_SuperAdminWithPermissionWithoutOwnership_Succeeds()
    {
        SeedRole(SuperAdminKeys.Role);
        var role = SeedRole("Operator");
        var actor = SeedUser("actor");
        var superAdminRole = _context.Roles.Single(
            x => x.NormalizedName == SuperAdminKeys.Role.ToUpperInvariant());
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.True(result.Success, result.Message);
        Assert.False(UserHasRole(actor.Id, "Operator"));
        Assert.True(UserHasRole(target.Id, "Operator"));
        Assert.Contains(AuditActions.AssignRole, audit.Actions);
    }

    // ---------------------------------------------------------------
    // 5. SuperAdmin WITHOUT the assignment permission -> denied
    //    (the bypass never covers the permission requirement).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_SuperAdminWithoutPermission_IsDenied()
    {
        SeedRole(SuperAdminKeys.Role);
        var role = SeedRole("Operator");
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

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [role.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "permission",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, "Operator"));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // 6. Protected SuperAdmin role through the ordinary assignment
    //    path -> denied even for a SuperAdmin holding the assignment
    //    permission (the portal-only guard is never bypassed).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Assign_ProtectedSuperAdminRole_IsDeniedEvenForSuperAdmin()
    {
        var superAdminRole = SeedRole(SuperAdminKeys.Role);
        var actor = SeedUser("actor");
        GrantRoleMembership(actor.Id, superAdminRole.Id);
        var target = SeedUser("target");
        var audit = new RecordingAuditService();

        var service = CreateService(
            new FakeCurrentUser { UserId = actor.Id },
            WithAssignPermission(),
            audit);

        var result = await service.AssignRolesAsync(
            target.Id,
            new AssignUserRolesDto { RoleIds = [superAdminRole.Id] });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(UserHasRole(target.Id, SuperAdminKeys.Role));
        Assert.Empty(audit.Actions);
    }
}
