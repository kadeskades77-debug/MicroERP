using MicroERP.Application.Authorization;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Authorization;

public class PermissionSeeder
{
    private const string AdminBootstrapEmail = "admin@microerp.com";

    private readonly ApplicationDbContext _context;
    private readonly RoleManager<ApplicationRole> _roleManager;

    public PermissionSeeder(
        ApplicationDbContext context,
        RoleManager<ApplicationRole> roleManager)
    {
        _context = context;
        _roleManager = roleManager;
    }

    // =========================================================
    // Seed
    // =========================================================

    public async Task SeedAsync(
        IEnumerable<IPermissionDefinitionProvider> providers,
        IEnumerable<IMultiPermissionDefinitionProvider> multiProviders)
    {
        var strategy =
            _context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                // =================================================
                // Single Group Providers
                // =================================================

                foreach (var provider in providers)
                {
                    await SeedProviderAsync(provider);
                }

                // =================================================
                // Multi Group Providers
                // =================================================

                foreach (var provider in multiProviders)
                {
                    await SeedMultiProviderAsync(provider);
                }

                // =================================================
                // Super Admin Group
                // =================================================

                var superAdminGroup =
                    await EnsureSuperAdminGroupAsync();

                // =================================================
                // Super Admin Role
                // =================================================

                await EnsureSuperAdminRoleAsync();

                // =================================================
                // Link All Permissions
                // =================================================

                await LinkSuperAdminPermissionsAsync(
                    superAdminGroup);

                // =================================================
                // A6: Remove Protected SuperAdmin.* Links
                // (scoped cleanup of legacy rows on the generic group)
                // =================================================

                await CleanupProtectedSuperAdminGroupLinksAsync(
                    superAdminGroup);

                // =================================================
                // Super Admin Promoter Role + Group Link
                // =================================================

                await EnsureSuperAdminPromoterRoleAsync();

                await EnsureSuperAdminPromoterGroupLinkAsync();

                // =================================================
                // Admin Bootstrap: ManagePromoters Assignment
                // (no user is ever created here)
                // =================================================

                await EnsureAdminPromotionManagersAssignmentAsync();

                // =================================================
                // P3: Link Every Ordinary Group To SuperAdmin Role
                // (runs only after the SuperAdmin Role and ALL
                // provider groups - including soft-deleted ones
                // restored above - have been ensured)
                // =================================================

                await LinkOrdinaryGroupsToSuperAdminRoleAsync();

                // =================================================
                // Save
                // =================================================

                await _context.SaveChangesAsync();

                // =================================================
                // Commit
                // =================================================

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        });
    }

    // =========================================================
    // Seed Single Group Provider
    // =========================================================

    private async Task SeedProviderAsync(
        IPermissionDefinitionProvider provider)
    {
        var groupDefinition =
            provider.Group;

        var group =
            await EnsurePermissionGroupAsync(
                groupDefinition);

        foreach (var permissionDefinition
                 in provider.GetPermissions())
        {
            await EnsurePermissionAsync(
                permissionDefinition,
                group);
        }
    }

    // =========================================================
    // Seed Multi Group Provider
    // =========================================================

    private async Task SeedMultiProviderAsync(
        IMultiPermissionDefinitionProvider provider)
    {
        // =========================================================
        // Ensure Groups
        // =========================================================

        foreach (var groupDefinition in provider.Groups)
        {
            await EnsurePermissionGroupAsync(
                groupDefinition);
        }

        // =========================================================
        // Ensure Permissions
        // =========================================================

        foreach (var permissionDefinition
                 in provider.GetPermissions())
        {
            if (string.IsNullOrWhiteSpace(
                permissionDefinition.GroupKey))
            {
                throw new InvalidOperationException(
                    $"Permission '{permissionDefinition.Key}' " +
                    $"does not have a GroupKey.");
            }

            var group =
                await _context.PermissionGroups
                    .FirstOrDefaultAsync(
                        x =>
                            x.Key ==
                            permissionDefinition.GroupKey);

            if (group is null)
            {
                throw new InvalidOperationException(
                    $"Permission group " +
                    $"'{permissionDefinition.GroupKey}' " +
                    $"was not found for permission " +
                    $"'{permissionDefinition.Key}'.");
            }

            await EnsurePermissionAsync(
                permissionDefinition,
                group);
        }
    }

    // =========================================================
    // Ensure Permission Group
    // =========================================================

    private async Task<PermissionGroup>
        EnsurePermissionGroupAsync(
            PermissionGroupDefinition definition)
    {
        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x =>
                        x.Key == definition.Key);

        // =========================================================
        // Create
        // =========================================================

        if (group is null)
        {
            group =
                new PermissionGroup
                {
                    Key = definition.Key,
                    Name = definition.Name,
                    Description = definition.Description,
                    IsSystem = definition.IsSystem
                };

            await _context.PermissionGroups.AddAsync(
                group);

            await _context.SaveChangesAsync();

            return group;
        }

        // =========================================================
        // Restore Soft Deleted Group
        // =========================================================

        if (group.IsDeleted)
        {
            group.IsDeleted = false;
            group.IsActive = true;
        }

        // =========================================================
        // Update Definition
        // =========================================================

        group.Name =
            definition.Name;

        group.Description =
            definition.Description;

        group.IsSystem =
            definition.IsSystem;

        return group;
    }

    // =========================================================
    // Ensure Permission
    // =========================================================

    private async Task EnsurePermissionAsync(
        PermissionDefinition definition,
        PermissionGroup group)
    {
        var permission =
            await _context.Permissions
                .FirstOrDefaultAsync(
                    x =>
                        x.Key == definition.Key);

        // =========================================================
        // Create Permission
        // =========================================================

        if (permission is null)
        {
            permission =
                new Permission
                {
                    Key = definition.Key,
                    Name = definition.Name,
                    Description = definition.Description
                };

            await _context.Permissions.AddAsync(
                permission);

            await _context.SaveChangesAsync();
        }
        else
        {
            // =====================================================
            // Restore Soft Deleted Permission
            // =====================================================

            if (permission.IsDeleted)
            {
                permission.IsDeleted = false;
                permission.IsActive = true;
            }

            // =====================================================
            // Update Definition
            // =====================================================

            permission.Name =
                definition.Name;

            permission.Description =
                definition.Description;
        }

        // =========================================================
        // Ensure Group Permission
        // =========================================================

        await EnsureGroupPermissionAsync(
            group.Id,
            permission.Id);
    }

    // =========================================================
    // Ensure Group Permission
    // =========================================================

    private async Task EnsureGroupPermissionAsync(
        int groupId,
        int permissionId)
    {
        // =========================================================
        // Check Database
        // =========================================================

        var existsInDatabase =
            await _context.PermissionGroupPermissions
                .AnyAsync(
                    x =>
                        x.PermissionGroupId == groupId &&
                        x.PermissionId == permissionId);

        if (existsInDatabase)
            return;

        // =========================================================
        // Check Change Tracker
        // =========================================================

        var existsInTracker =
            _context.ChangeTracker
                .Entries<PermissionGroupPermission>()
                .Any(
                    x =>
                        x.Entity.PermissionGroupId == groupId &&
                        x.Entity.PermissionId == permissionId &&
                        x.State != EntityState.Deleted);

        if (existsInTracker)
            return;

        // =========================================================
        // Add Relation
        // =========================================================

        await _context.PermissionGroupPermissions
            .AddAsync(
                new PermissionGroupPermission
                {
                    PermissionGroupId = groupId,
                    PermissionId = permissionId
                });
    }

    // =========================================================
    // Ensure Super Admin Group
    // =========================================================

    private async Task<PermissionGroup>
        EnsureSuperAdminGroupAsync()
    {
        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x =>
                        x.Key ==
                        SuperAdminKeys.Group);

        // =========================================================
        // Create Group
        // =========================================================

        if (group is null)
        {
            group =
                new PermissionGroup
                {
                    Key = SuperAdminKeys.Group,
                    Name = "Super Admin",
                    Description =
                        "Full system permissions.",
                    IsSystem = true
                };

            await _context.PermissionGroups.AddAsync(
                group);

            await _context.SaveChangesAsync();

            return group;
        }

        // =========================================================
        // Restore Soft Deleted Group
        // =========================================================

        if (group.IsDeleted)
        {
            group.IsDeleted = false;
            group.IsActive = true;
        }

        // =========================================================
        // Update Group
        // =========================================================

        group.Name =
            "Super Admin";

        group.Description =
            "Full system permissions.";

        group.IsSystem =
            true;

        return group;
    }

    // =========================================================
    // Ensure Super Admin Role
    // =========================================================

    private async Task<ApplicationRole>
        EnsureSuperAdminRoleAsync()
    {
        var role =
            await _roleManager
                .FindByNameAsync(
                    SuperAdminKeys.Role);

        // =========================================================
        // Existing Role
        // =========================================================

        if (role is not null)
            return role;

        // =========================================================
        // Create Role
        // =========================================================

        role =
            new ApplicationRole
            {
                Name = SuperAdminKeys.Role,
                Description =
                    "Full system administrator role.",
                IsSystem = true
            };

        var result =
            await _roleManager.CreateAsync(
                role);

        // =========================================================
        // Validate Result
        // =========================================================

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join(
                    Environment.NewLine,
                    result.Errors
                        .Select(
                            x => x.Description)));
        }

        return role;
    }

    // =========================================================
    // Link All Permissions To Super Admin
    // =========================================================

    private async Task LinkSuperAdminPermissionsAsync(
        PermissionGroup group)
    {
        // =========================================================
        // Get Active Permissions
        // =========================================================

        var allPermissions =
            await _context.Permissions
                .Where(
                    x =>
                        !x.IsDeleted)
                .ToListAsync();

        // =========================================================
        // Get Existing Links From Database
        // =========================================================

        var linkedIds =
            await _context.PermissionGroupPermissions
                .Where(
                    x =>
                        x.PermissionGroupId ==
                        group.Id)
                .Select(
                    x =>
                        x.PermissionId)
                .ToListAsync();

        // =========================================================
        // Get Existing Links From Change Tracker
        // =========================================================

        var trackedPermissionIds =
            _context.ChangeTracker
                .Entries<PermissionGroupPermission>()
                .Where(
                    x =>
                        x.Entity.PermissionGroupId ==
                            group.Id &&
                        x.State !=
                            EntityState.Deleted)
                .Select(
                    x =>
                        x.Entity.PermissionId)
                .ToHashSet();

        // =========================================================
        // Add Missing Permissions
        // =========================================================

        var missing =
            allPermissions
                .Where(
                    permission =>
                        // A3: protected SuperAdmin.* permissions are never
                        // linked into the generic SuperAdmin group.
                        !permission.Key.StartsWith(
                            SuperAdminKeys.ProtectedPermissionPrefix) &&
                        !linkedIds.Contains(
                            permission.Id) &&
                        !trackedPermissionIds.Contains(
                            permission.Id))
                .Select(
                    permission =>
                        new PermissionGroupPermission
                        {
                            PermissionGroupId =
                                group.Id,

                            PermissionId =
                                permission.Id
                        })
                .ToList();

        if (missing.Count == 0)
            return;

        await _context.PermissionGroupPermissions
            .AddRangeAsync(
                missing);
    }

    // =========================================================
    // A6: Cleanup Protected Permissions On Generic Super Admin Group
    // =========================================================

    private async Task CleanupProtectedSuperAdminGroupLinksAsync(
        PermissionGroup group)
    {
        // =========================================================
        // Verify Exact Target Group
        // =========================================================

        if (!string.Equals(
                group.Key,
                SuperAdminKeys.Group,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // =========================================================
        // Collect Affected Links (prefix-scoped)
        // =========================================================

        var affected =
            await _context.PermissionGroupPermissions
                .Where(
                    x =>
                        x.PermissionGroupId ==
                            group.Id &&
                        x.Permission.Key.StartsWith(
                            SuperAdminKeys.ProtectedPermissionPrefix))
                .ToListAsync();

        if (affected.Count == 0)
            return;

        // =========================================================
        // Remove
        // =========================================================

        _context.PermissionGroupPermissions
            .RemoveRange(affected);
    }

    // =========================================================
    // Ensure Super Admin Promoter Role
    // =========================================================

    private async Task EnsureSuperAdminPromoterRoleAsync()
    {
        var exists =
            await _roleManager.RoleExistsAsync(
                SuperAdminKeys.PromoterRole);

        if (exists)
            return;

        var result =
            await _roleManager.CreateAsync(
                new ApplicationRole
                {
                    Name = SuperAdminKeys.PromoterRole,
                    Description =
                        "Promotes users to SuperAdmin through the SuperAdmin portal.",
                    IsSystem = true
                });

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join(
                    Environment.NewLine,
                    result.Errors
                        .Select(
                            x =>
                                x.Description)));
        }
    }

    // =========================================================
    // Link Promoter Role To Promoter Group
    // =========================================================

    private async Task EnsureSuperAdminPromoterGroupLinkAsync()
    {
        var role =
            await _roleManager.FindByNameAsync(
                SuperAdminKeys.PromoterRole);

        if (role is null)
            return;

        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x =>
                        x.Key ==
                        SuperAdminKeys.PromoterGroup);

        if (group is null)
            return;

        var existsInDatabase =
            await _context.RolePermissionGroups
                .AnyAsync(
                    x =>
                        x.RoleId == role.Id &&
                        x.PermissionGroupId ==
                            group.Id);

        if (existsInDatabase)
            return;

        var existsInTracker =
            _context.ChangeTracker
                .Entries<RolePermissionGroup>()
                .Any(
                    x =>
                        x.Entity.RoleId == role.Id &&
                        x.Entity.PermissionGroupId ==
                            group.Id &&
                        x.State !=
                            EntityState.Deleted);

        if (existsInTracker)
            return;

        await _context.RolePermissionGroups
            .AddAsync(
                new RolePermissionGroup
                {
                    RoleId = role.Id,
                    PermissionGroupId = group.Id
                });
    }

    // =========================================================
    // P3: Link Every Ordinary Group To The SuperAdmin Role
    // (startup backfill; idempotent; existing links preserved)
    // =========================================================

    private async Task LinkOrdinaryGroupsToSuperAdminRoleAsync()
    {
        // =========================================================
        // Flush pending provider work first (soft-deleted restores
        // are still only in the change tracker here) so the
        // active-group query below sees restored rows as active
        // inside this same startup cycle.
        // =========================================================

        await _context.SaveChangesAsync();

        // =========================================================
        // SuperAdmin Role
        // =========================================================

        var role =
            await _roleManager
                .FindByNameAsync(
                    SuperAdminKeys.Role);

        if (role is null)
            return;

        // =========================================================
        // Active Groups Only
        // (provider restore above already un-deletes soft-deleted
        // groups in this same startup cycle, so restored groups are
        // linked here without a second seed run)
        // =========================================================

        var groups =
            await _context.PermissionGroups
                .Where(x => !x.IsDeleted)
                .ToListAsync();

        foreach (var group in groups)
        {
            // =========================================================
            // Protected Groups Excluded (SuperAdminKeys is the single
            // spelling of the protected keys)
            // =========================================================

            if (SuperAdminKeys.IsProtectedGroupKey(group.Key))
                continue;

            // =========================================================
            // Database Check
            // =========================================================

            var existsInDatabase =
                await _context.RolePermissionGroups
                    .AnyAsync(
                        x =>
                            x.RoleId == role.Id &&
                            x.PermissionGroupId ==
                                group.Id);

            if (existsInDatabase)
                continue;

            // =========================================================
            // Change Tracker Check
            // =========================================================

            var existsInTracker =
                _context.ChangeTracker
                    .Entries<RolePermissionGroup>()
                    .Any(
                        x =>
                            x.Entity.RoleId == role.Id &&
                            x.Entity.PermissionGroupId ==
                                group.Id &&
                            x.State !=
                                EntityState.Deleted);

            if (existsInTracker)
                continue;

            // =========================================================
            // Add Link (existing links are never removed)
            // =========================================================

            await _context.RolePermissionGroups
                .AddAsync(
                    new RolePermissionGroup
                    {
                        RoleId = role.Id,
                        PermissionGroupId = group.Id
                    });
        }
    }

    // =========================================================
    // Admin Bootstrap: Assign ManagePromoters Carrier Group
    // (existing admin@microerp.com only; never creates a user)
    // =========================================================

    private async Task EnsureAdminPromotionManagersAssignmentAsync()
    {
        // =========================================================
        // Locate Existing Admin (No Creation)
        // =========================================================

        var admin =
            await _context.Users
                .FirstOrDefaultAsync(
                    x =>
                        x.Email ==
                        AdminBootstrapEmail);

        if (admin is null)
            return;

        // =========================================================
        // Locate Carrier Group
        // =========================================================

        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x =>
                        x.Key ==
                        SuperAdminKeys.PromotionManagersGroup);

        if (group is null)
            return;

        // =========================================================
        // Database Check
        // =========================================================

        var existsInDatabase =
            await _context.UserPermissionAssignments
                .AnyAsync(
                    x =>
                        x.UserId == admin.Id &&
                        x.PermissionGroupId ==
                            group.Id);

        if (existsInDatabase)
            return;

        // =========================================================
        // Change Tracker Check
        // =========================================================

        var existsInTracker =
            _context.ChangeTracker
                .Entries<UserPermissionAssignment>()
                .Any(
                    x =>
                        x.Entity.UserId == admin.Id &&
                        x.Entity.PermissionGroupId ==
                            group.Id &&
                        x.State !=
                            EntityState.Deleted);

        if (existsInTracker)
            return;

        // =========================================================
        // Add Assignment
        // =========================================================

        await _context.UserPermissionAssignments
            .AddAsync(
                new UserPermissionAssignment
                {
                    UserId = admin.Id,
                    PermissionGroupId = group.Id
                });
    }
}