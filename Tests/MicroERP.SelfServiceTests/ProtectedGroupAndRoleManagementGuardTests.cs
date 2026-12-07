using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.PermissionGroups.DTOs;
using MicroERP.Application.Features.Authorization.Roles.DTOs;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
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

// P2 protected SuperAdmin management guards:
//  - G1: PermissionGroupService can never add/remove/wipe permissions
//    on a protected group (SuperAdmin / SuperAdminPromoter /
//    SuperAdminPromotionManagers), even for a SuperAdmin actor.
//  - G2: PermissionGroupService can never create a group with a
//    protected key, nor rename a group into a protected key.
//  - G3: RoleService can never create/rename/delete a protected role.
// InMemory harness mirrors UserRoleAssignmentAuthorizationTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class ProtectedGroupAndRoleManagementGuardTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public ProtectedGroupAndRoleManagementGuardTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"protected-group-role-guards-{Guid.NewGuid()}")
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

    private FakeCurrentUser _currentUser = new();

    private PermissionGroupService CreatePermissionGroupService(
        RecordingAuditService audit)
    {
        _currentUser = new FakeCurrentUser { UserId = "actor" };

        return new PermissionGroupService(
            _context,
            new StubAuthorizationManager(),
            audit,
            new PermissionGroupQueries(_context),
            _currentUser,
            new SuperAdminResolver(_context),
            CreateUserManager());
    }

    private RoleService CreateRoleService(RecordingAuditService audit) =>
        new(
            _context,
            CreateRoleManager(),
            audit);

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

    private void LinkPermission(int groupId, int permissionId)
    {
        _context.PermissionGroupPermissions.Add(
            new PermissionGroupPermission
            {
                PermissionGroupId = groupId,
                PermissionId = permissionId,
            });
        _context.SaveChanges();
    }

    private bool HasLink(int groupId, int permissionId) =>
        _context.PermissionGroupPermissions.Any(x =>
            x.PermissionGroupId == groupId &&
            x.PermissionId == permissionId);

    // The actor is a SuperAdmin so every guard below must still hold
    // for the strongest ordinary-flow actor.
    private void MakeActorSuperAdmin()
    {
        var superAdminRole = new ApplicationRole
        {
            Id = $"role-superadmin-{Guid.NewGuid()}",
            Name = SuperAdminKeys.Role,
            NormalizedName = SuperAdminKeys.Role.ToUpperInvariant(),
            IsSystem = true,
        };

        _context.Roles.Add(superAdminRole);
        _context.Users.Add(new ApplicationUser
        {
            Id = "actor",
            UserName = "actor",
            FullName = "actor",
            Email = "actor@test.local",
            IsActive = true,
        });
        _context.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string>
        {
            UserId = "actor",
            RoleId = superAdminRole.Id,
        });
        _context.SaveChanges();
    }

    // ---------------------------------------------------------------
    // G1: protected groups — Add / Remove / RemoveAll denied even for
    // a SuperAdmin actor.
    // ---------------------------------------------------------------

    [Fact]
    public async Task AddPermissions_ProtectedGroup_IsDeniedEvenForSuperAdmin()
    {
        MakeActorSuperAdmin();
        var group = SeedGroup(SuperAdminKeys.Group, isSystem: true);
        var permission = SeedPermission("HR.Employee.View");
        var audit = new RecordingAuditService();
        var service = CreatePermissionGroupService(audit);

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
        Assert.False(HasLink(group.Id, permission.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemovePermissions_ProtectedGroup_IsDeniedEvenForSuperAdmin()
    {
        MakeActorSuperAdmin();
        var group = SeedGroup(
            SuperAdminKeys.PromotionManagersGroup,
            isSystem: true);
        var permission = SeedPermission("HR.Employee.View");
        LinkPermission(group.Id, permission.Id);
        var audit = new RecordingAuditService();
        var service = CreatePermissionGroupService(audit);

        var result = await service.RemovePermissionsFromGroupAsync(
            group.Id,
            new RemovePermissionsFromGroupDto
            {
                PermissionKeys = [permission.Key],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(HasLink(group.Id, permission.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveAllPermissions_ProtectedGroup_IsDeniedEvenForSuperAdmin()
    {
        MakeActorSuperAdmin();
        var group = SeedGroup(SuperAdminKeys.PromoterGroup, isSystem: true);
        var permission = SeedPermission("HR.Employee.View");
        LinkPermission(group.Id, permission.Id);
        var audit = new RecordingAuditService();
        var service = CreatePermissionGroupService(audit);

        var result = await service.RemoveAllPermissionsFromGroupAsync(
            group.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(HasLink(group.Id, permission.Id));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // G2: protected keys — Create / Update denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Create_ProtectedGroupKey_IsDenied()
    {
        var audit = new RecordingAuditService();
        var service = CreatePermissionGroupService(audit);

        var result = await service.CreateAsync(
            new CreatePermissionGroupDto
            {
                Name = "Fake Promoters",
                Key = SuperAdminKeys.PromoterGroup,
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(_context.PermissionGroups.Any(x =>
            x.Key == SuperAdminKeys.PromoterGroup));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Update_RenameIntoProtectedGroupKey_IsDenied()
    {
        var group = SeedGroup("Ordinary");
        var audit = new RecordingAuditService();
        var service = CreatePermissionGroupService(audit);

        var result = await service.UpdateAsync(
            group.Id,
            new UpdatePermissionGroupDto
            {
                Name = "Ordinary",
                Key = SuperAdminKeys.PromotionManagersGroup,
            });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        var reloaded = _context.PermissionGroups.Single(x => x.Id == group.Id);
        Assert.Equal("Ordinary", reloaded.Key);
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // G3: protected role names — Create / Update / Delete denied.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Create_ProtectedRoleName_IsDenied()
    {
        var audit = new RecordingAuditService();
        var service = CreateRoleService(audit);

        var result = await service.CreateAsync(
            new CreateRoleDto { Name = SuperAdminKeys.PromoterRole });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.False(_context.Roles.Any(x =>
            x.NormalizedName ==
            SuperAdminKeys.PromoterRole.ToUpperInvariant()));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Update_RenameIntoProtectedRoleName_IsDenied()
    {
        var role = new ApplicationRole
        {
            Id = $"role-operator-{Guid.NewGuid()}",
            Name = "Operator",
            NormalizedName = "OPERATOR",
            IsSystem = false,
        };
        _context.Roles.Add(role);
        _context.SaveChanges();

        var audit = new RecordingAuditService();
        var service = CreateRoleService(audit);

        var result = await service.UpdateAsync(
            role.Id,
            new UpdateRoleDto { Name = SuperAdminKeys.Role });

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);

        var reloaded = _context.Roles.Single(x => x.Id == role.Id);
        Assert.Equal("Operator", reloaded.Name);
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Delete_ProtectedRole_IsDenied()
    {
        // Simulated drift: a non-system row carrying the protected name.
        var role = new ApplicationRole
        {
            Id = $"role-protected-{Guid.NewGuid()}",
            Name = SuperAdminKeys.PromoterRole,
            NormalizedName = SuperAdminKeys.PromoterRole.ToUpperInvariant(),
            IsSystem = false,
        };
        _context.Roles.Add(role);
        _context.SaveChanges();

        var audit = new RecordingAuditService();
        var service = CreateRoleService(audit);

        var result = await service.DeleteAsync(role.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(_context.Roles.Any(x => x.Id == role.Id));
        Assert.Empty(audit.Actions);
    }
}
