using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MicroERP.SelfServiceTests;

// A3/A6 - the legacy generic "SuperAdmin" Permission Group is excluded
// from the protected SuperAdmin.* capabilities:
//  - the seeder never links a SuperAdmin.* permission into that group;
//  - a pre-existing (legacy/polluted) SuperAdmin.* link is removed when
//    the cleanup seeder runs;
//  - ordinary, non-protected permissions keep their normal behaviour
//    (still linked into the legacy group, ordinary groups still linked
//    to the SuperAdmin Role by the P3 backfill).
// InMemory harness mirrors SuperAdminRoleOnlyIdentityTests (no
// application start, no migrations, no shared MicroERP database).
public sealed class SuperAdminLegacyGroupPermissionExclusionTests
    : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;
    private readonly ApplicationDbContext _context;

    public SuperAdminLegacyGroupPermissionExclusionTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"p-legacy-superadmin-group-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
    }

    public void Dispose() => _context.Dispose();

    // ---------------------------------------------------------------
    // Stubs / fixtures.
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

    private PermissionGroup SeedGroup(string key, bool isSystem = true)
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

    private PermissionGroup LegacyGroup() =>
        _context.PermissionGroups
            .Single(x => x.Key == SuperAdminKeys.Group);

    private PermissionGroup? FindGroup(string key) =>
        _context.PermissionGroups
            .FirstOrDefault(x => x.Key == key);

    // Permission keys linked into a group, ordered for stable asserts.
    private string[] PermissionKeysOf(int groupId) =>
        _context.PermissionGroupPermissions
            .Where(x => x.PermissionGroupId == groupId)
            .Select(x => x.Permission.Key)
            .ToArray()
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

    private bool HasLink(int groupId, string permissionKey) =>
        _context.PermissionGroupPermissions.Any(x =>
            x.PermissionGroupId == groupId &&
            x.Permission.Key == permissionKey);

    // Mirrors Program.cs:493 - the real capability provider is part of
    // the run, so SuperAdmin.* permissions genuinely exist before the
    // legacy-group link/cleanup steps execute.
    private static Task SeedAsync(PermissionSeeder seeder) =>
        seeder.SeedAsync(
            Array.Empty<IPermissionDefinitionProvider>(),
            new IMultiPermissionDefinitionProvider[]
            {
                new SuperAdminDefinitionProvider(),
            });

    // ---------------------------------------------------------------
    // A3: the seeder never links a protected SuperAdmin.* permission
    // into the legacy generic SuperAdmin group - even though the
    // SuperAdminDefinitionProvider really creates both capabilities.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_SuperAdminDefinitionPermissions_AreNeverLinkedIntoTheLegacySuperAdminGroup()
    {
        SeedRole(SuperAdminKeys.Role);
        var legacy = SeedGroup(SuperAdminKeys.Group, isSystem: true);
        var ordinary = SeedPermission("HR.Employee.View");

        await SeedAsync(CreateSeeder());

        // The provider really did create both protected capabilities ...
        Assert.NotNull(
            _context.Permissions.SingleOrDefault(x =>
                x.Key == SuperAdminPermissions.Promote));
        Assert.NotNull(
            _context.Permissions.SingleOrDefault(x =>
                x.Key == SuperAdminPermissions.ManagePromoters));

        // ... and each landed in its own carrier group ...
        var promoter = FindGroup(SuperAdminKeys.PromoterGroup);
        var managers = FindGroup(SuperAdminKeys.PromotionManagersGroup);

        Assert.NotNull(promoter);
        Assert.NotNull(managers);
        Assert.True(HasLink(
            promoter!.Id, SuperAdminPermissions.Promote));
        Assert.True(HasLink(
            managers!.Id, SuperAdminPermissions.ManagePromoters));

        // ... but the legacy generic group carries NONE of them (A3).
        var legacyKeys = PermissionKeysOf(legacy.Id);

        Assert.DoesNotContain(
            legacyKeys,
            k => k.StartsWith(
                SuperAdminKeys.ProtectedPermissionPrefix,
                StringComparison.OrdinalIgnoreCase));
        Assert.False(HasLink(
            legacy.Id, SuperAdminPermissions.Promote));
        Assert.False(HasLink(
            legacy.Id, SuperAdminPermissions.ManagePromoters));

        // Ordinary permissions are still linked (unchanged behaviour).
        Assert.Contains(legacyKeys, k => k == ordinary.Key);
    }

    // ---------------------------------------------------------------
    // A3: an ordinary, non-protected permission is still linked into
    // the legacy generic SuperAdmin group by the same seeder run, so
    // the exclusion above is a targeted filter - not a blanked stop.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_OrdinaryPermission_IsStillLinkedIntoTheLegacySuperAdminGroup()
    {
        SeedRole(SuperAdminKeys.Role);
        var legacy = SeedGroup(SuperAdminKeys.Group, isSystem: true);
        var ordinary = SeedPermission("HR.Employee.View");
        LinkGroupPermission(legacy.Id, ordinary.Id);

        // A second, never-linked ordinary permission is picked up.
        var pending = SeedPermission("Payroll.PayrollPeriod.View");

        await SeedAsync(CreateSeeder());

        Assert.True(HasLink(legacy.Id, ordinary.Key));
        Assert.True(HasLink(legacy.Id, pending.Key));
        Assert.NotEmpty(PermissionKeysOf(legacy.Id));
    }

    // ---------------------------------------------------------------
    // A6: a pre-existing (legacy/polluted) SuperAdmin.* link on the
    // generic SuperAdmin group is removed by the cleanup seeder, while
    // the ordinary link on the same group survives untouched.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_ExistingLegacySuperAdminCapabilityLink_IsRemovedByCleanup()
    {
        SeedRole(SuperAdminKeys.Role);
        var legacy = SeedGroup(SuperAdminKeys.Group, isSystem: true);

        var polluted = SeedPermission(SuperAdminPermissions.Promote);
        var ordinary = SeedPermission("HR.Employee.View");

        // Pre-existing pollution: the protected capability is linked.
        LinkGroupPermission(legacy.Id, polluted.Id);
        LinkGroupPermission(legacy.Id, ordinary.Id);

        Assert.True(HasLink(legacy.Id, SuperAdminPermissions.Promote));

        await SeedAsync(CreateSeeder());

        // A6: the protected link is gone ...
        Assert.False(HasLink(legacy.Id, SuperAdminPermissions.Promote));
        Assert.DoesNotContain(
            PermissionKeysOf(legacy.Id),
            k => k.StartsWith(
                SuperAdminKeys.ProtectedPermissionPrefix,
                StringComparison.OrdinalIgnoreCase));

        // ... and nothing else about the group changed.
        Assert.True(HasLink(legacy.Id, ordinary.Key));
        Assert.NotNull(
            _context.PermissionGroups.Single(x =>
                x.Key == SuperAdminKeys.Group));
    }

    // ---------------------------------------------------------------
    // A6 scoped to the generic group only: the same polluted link on a
    // NON-legacy group is left alone by the cleanup (proves the
    // cleanup is not a broad SuperAdmin.* wipe).
    // ---------------------------------------------------------------

    [Fact]
    public async Task Seed_CleanupDoesNotTouchCapabilityLinksOnOtherGroups()
    {
        SeedRole(SuperAdminKeys.Role);
        SeedGroup(SuperAdminKeys.Group, isSystem: true);

        var carrier = SeedGroup(
            SuperAdminKeys.PromoterGroup, isSystem: true);
        var capability = SeedPermission(SuperAdminPermissions.Promote);
        LinkGroupPermission(carrier.Id, capability.Id);

        await SeedAsync(CreateSeeder());

        Assert.True(
            HasLink(carrier.Id, SuperAdminPermissions.Promote));
    }
}
