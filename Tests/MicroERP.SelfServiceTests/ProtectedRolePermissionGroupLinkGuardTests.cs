using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.DTOs;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Services;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MicroERP.Persistence;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P2 SuperAdmin Role group-link protection:
//  every RolePermissionGroupService mutation (Add / Replace /
//  RemoveOne / RemoveAll) rejects requests whose TARGET ROLE is a
//  protected SuperAdmin role, unconditionally - the service never
//  consults actor identity, so a SuperAdmin caller (who passes the
//  endpoint policy) cannot bypass it either. Ordinary roles keep
//  normal multi-key link management, and the pre-existing
//  protected-GROUP guards stay intact.
// InMemory harness mirrors ProtectedGroupAndRoleManagementGuardTests
// (no application start, no migrations, no shared MicroERP database).
public sealed class ProtectedRolePermissionGroupLinkGuardTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public ProtectedRolePermissionGroupLinkGuardTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"protected-role-link-guards-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
    }

    public void Dispose() => _context.Dispose();

    // ---------------------------------------------------------------
    // Stubs.
    // ---------------------------------------------------------------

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

    private RolePermissionGroupService CreateService(
        RecordingAuditService audit) =>
        new(
            _context,
            CreateRoleManager(),
            audit,
            new StubAuthorizationManager());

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

    private PermissionGroup SeedGroup(string key)
    {
        var group = new PermissionGroup
        {
            Key = key,
            Name = key,
        };

        _context.PermissionGroups.Add(group);
        _context.SaveChanges();

        return group;
    }

    private void LinkRole(string roleId, int groupId)
    {
        _context.RolePermissionGroups.Add(
            new MicroERP.Domain.Identity.RolePermissionGroup
            {
                RoleId = roleId,
                PermissionGroupId = groupId,
            });
        _context.SaveChanges();
    }

    private int CountLinks(string roleId) =>
        _context.RolePermissionGroups.Count(x =>
            x.RoleId == roleId);

    private bool HasLink(string roleId, int groupId) =>
        _context.RolePermissionGroups.Any(x =>
            x.RoleId == roleId &&
            x.PermissionGroupId == groupId);

    // Models the strongest caller: a user who holds the SuperAdmin
    // role (so endpoint policies let them through). The service never
    // consults actor identity, so every guard below must still hold.
    private ApplicationRole SeedSuperAdminActor()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);

        _context.Users.Add(new ApplicationUser
        {
            Id = "actor",
            UserName = "actor",
            FullName = "actor",
            Email = "actor@test.local",
            IsActive = true,
        });
        _context.UserRoles.Add(
            new IdentityUserRole<string>
            {
                UserId = "actor",
                RoleId = superAdminRole.Id,
            });
        _context.SaveChanges();

        return superAdminRole;
    }

    private static void AssertDenied(Result result)
    {
        Assert.False(result.Success);
        Assert.Contains(
            "SuperAdmin portal",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------
    // SuperAdmin Role target: Add / Replace / RemoveOne / RemoveAll
    // denied for ordinary AND SuperAdmin actors (8 tests).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_ToSuperAdminRole_Denied_ForOrdinaryActor()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);
        var group = SeedGroup("HR");
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKeys = [group.Key],
            });

        AssertDenied(result);
        Assert.Equal(0, CountLinks(superAdminRole.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Add_ToSuperAdminRole_Denied_EvenForSuperAdminActor()
    {
        var superAdminRole = SeedSuperAdminActor();
        var group = SeedGroup("HR");
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKeys = [group.Key],
            });

        AssertDenied(result);
        Assert.Equal(0, CountLinks(superAdminRole.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_OnSuperAdminRole_Denied_ForOrdinaryActor()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);
        var existing = SeedGroup("HR");
        var replacement = SeedGroup("Finance");
        LinkRole(superAdminRole.Id, existing.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.ReplacePermissionGroupsAsync(
            new UpdateRolePermissionGroupsDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKeys = [replacement.Key],
            });

        AssertDenied(result);
        Assert.Equal(1, CountLinks(superAdminRole.Id));
        Assert.True(HasLink(superAdminRole.Id, existing.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task Replace_OnSuperAdminRole_Denied_EvenForSuperAdminActor()
    {
        var superAdminRole = SeedSuperAdminActor();
        var existing = SeedGroup("HR");
        var replacement = SeedGroup("Finance");
        LinkRole(superAdminRole.Id, existing.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.ReplacePermissionGroupsAsync(
            new UpdateRolePermissionGroupsDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKeys = [replacement.Key],
            });

        AssertDenied(result);
        Assert.Equal(1, CountLinks(superAdminRole.Id));
        Assert.True(HasLink(superAdminRole.Id, existing.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveOne_OnSuperAdminRole_Denied_ForOrdinaryActor()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);
        var group = SeedGroup("HR");
        LinkRole(superAdminRole.Id, group.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemovePermissionGroupAsync(
            new RemoveRolePermissionGroupDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKey = group.Key,
            });

        AssertDenied(result);
        Assert.True(HasLink(superAdminRole.Id, group.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveOne_OnSuperAdminRole_Denied_EvenForSuperAdminActor()
    {
        var superAdminRole = SeedSuperAdminActor();
        var group = SeedGroup("HR");
        LinkRole(superAdminRole.Id, group.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemovePermissionGroupAsync(
            new RemoveRolePermissionGroupDto
            {
                RoleId = superAdminRole.Id,
                PermissionGroupKey = group.Key,
            });

        AssertDenied(result);
        Assert.True(HasLink(superAdminRole.Id, group.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveAll_OnSuperAdminRole_Denied_ForOrdinaryActor()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        LinkRole(superAdminRole.Id, hr.Id);
        LinkRole(superAdminRole.Id, finance.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemoveAllPermissionGroupsAsync(
            superAdminRole.Id);

        AssertDenied(result);
        Assert.Equal(2, CountLinks(superAdminRole.Id));
        Assert.True(HasLink(superAdminRole.Id, hr.Id));
        Assert.True(HasLink(superAdminRole.Id, finance.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveAll_OnSuperAdminRole_Denied_EvenForSuperAdminActor()
    {
        var superAdminRole = SeedSuperAdminActor();
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        LinkRole(superAdminRole.Id, hr.Id);
        LinkRole(superAdminRole.Id, finance.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemoveAllPermissionGroupsAsync(
            superAdminRole.Id);

        AssertDenied(result);
        Assert.Equal(2, CountLinks(superAdminRole.Id));
        Assert.True(HasLink(superAdminRole.Id, hr.Id));
        Assert.True(HasLink(superAdminRole.Id, finance.Id));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // SuperAdminPromoter Role target: same protection (protected
    // role-name family used by G3).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_ToPromoterRole_Denied()
    {
        var promoterRole = SeedRole(
            SuperAdminKeys.PromoterRole,
            isSystem: true);
        var group = SeedGroup("HR");
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = promoterRole.Id,
                PermissionGroupKeys = [group.Key],
            });

        AssertDenied(result);
        Assert.Equal(0, CountLinks(promoterRole.Id));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // Ordinary Roles: normal multi-key management still works
    // (Add / Replace / RemoveOne / RemoveAll).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_MultipleKeys_ToOrdinaryRole_Succeeds()
    {
        var role = SeedRole("Operator");
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        var payroll = SeedGroup("Payroll");
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = role.Id,
                PermissionGroupKeys =
                    [hr.Key, finance.Key, payroll.Key],
            });

        Assert.True(result.Success);
        Assert.Equal(3, CountLinks(role.Id));
        Assert.Contains(AuditActions.Update, audit.Actions);
    }

    [Fact]
    public async Task Replace_MultipleKeys_OnOrdinaryRole_Succeeds()
    {
        var role = SeedRole("Operator");
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        var payroll = SeedGroup("Payroll");
        LinkRole(role.Id, hr.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.ReplacePermissionGroupsAsync(
            new UpdateRolePermissionGroupsDto
            {
                RoleId = role.Id,
                PermissionGroupKeys = [finance.Key, payroll.Key],
            });

        Assert.True(result.Success);
        Assert.Equal(2, CountLinks(role.Id));
        Assert.False(HasLink(role.Id, hr.Id));
        Assert.True(HasLink(role.Id, finance.Id));
        Assert.True(HasLink(role.Id, payroll.Id));
        Assert.Contains(AuditActions.Update, audit.Actions);
    }

    [Fact]
    public async Task RemoveOne_FromOrdinaryRole_Succeeds()
    {
        var role = SeedRole("Operator");
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        LinkRole(role.Id, hr.Id);
        LinkRole(role.Id, finance.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemovePermissionGroupAsync(
            new RemoveRolePermissionGroupDto
            {
                RoleId = role.Id,
                PermissionGroupKey = hr.Key,
            });

        Assert.True(result.Success);
        Assert.Equal(1, CountLinks(role.Id));
        Assert.True(HasLink(role.Id, finance.Id));
        Assert.Contains(AuditActions.Update, audit.Actions);
    }

    [Fact]
    public async Task RemoveAll_OnOrdinaryRole_Succeeds()
    {
        var role = SeedRole("Operator");
        var hr = SeedGroup("HR");
        var finance = SeedGroup("Finance");
        LinkRole(role.Id, hr.Id);
        LinkRole(role.Id, finance.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemoveAllPermissionGroupsAsync(
            role.Id);

        Assert.True(result.Success);
        Assert.Equal(0, CountLinks(role.Id));
        Assert.Contains(AuditActions.Update, audit.Actions);
    }

    // ---------------------------------------------------------------
    // Existing protected-GROUP behavior stays intact (regression).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Add_ProtectedGroupKey_ToOrdinaryRole_StillDenied()
    {
        var role = SeedRole("Operator");
        SeedGroup(SuperAdminKeys.Group);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.AddPermissionGroupsAsync(
            new AddRolePermissionGroupsDto
            {
                RoleId = role.Id,
                PermissionGroupKeys = [SuperAdminKeys.Group],
            });

        Assert.False(result.Success);
        Assert.Contains(
            "cannot be linked to roles here",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, CountLinks(role.Id));
        Assert.Empty(audit.Actions);
    }

    [Fact]
    public async Task RemoveAll_OnOrdinaryRole_WithProtectedLink_StillDenied()
    {
        // Simulated drift: an ordinary role carrying a protected link.
        var role = SeedRole("Operator");
        var protectedGroup = SeedGroup(SuperAdminKeys.Group);
        LinkRole(role.Id, protectedGroup.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.RemoveAllPermissionGroupsAsync(
            role.Id);

        Assert.False(result.Success);
        Assert.Contains(
            "This role has SuperAdmin permission group links",
            result.Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(HasLink(role.Id, protectedGroup.Id));
        Assert.Empty(audit.Actions);
    }

    // ---------------------------------------------------------------
    // Reads stay unaffected.
    // ---------------------------------------------------------------

    [Fact]
    public async Task GetRolePermissionGroups_OnSuperAdminRole_StillReadable()
    {
        var superAdminRole = SeedRole(
            SuperAdminKeys.Role,
            isSystem: true);
        var group = SeedGroup("HR");
        LinkRole(superAdminRole.Id, group.Id);
        var audit = new RecordingAuditService();
        var service = CreateService(audit);

        var result = await service.GetRolePermissionGroupsAsync(
            superAdminRole.Id);

        Assert.True(result.Success);
        Assert.Equal(
            "HR",
            Assert.Single(result.Data!.PermissionGroupKeys));
        Assert.Empty(audit.Actions);
    }
}
