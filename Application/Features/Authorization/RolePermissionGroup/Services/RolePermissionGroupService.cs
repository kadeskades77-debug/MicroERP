using MicroERP.Application.Authorization.Concurrency;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.DTOs;
using MicroERP.Application.Features.Authorization.RolePermissionGroup.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RolePermissionGroupEntity =
    MicroERP.Domain.Identity.RolePermissionGroup;

namespace MicroERP.Application.Features.Authorization.RolePermissionGroup.Services
{
   

    public class RolePermissionGroupService
        : IRolePermissionGroupService
    {
        private readonly IApplicationDbContext _context;
        private readonly RoleManager<ApplicationRole> _roleManager;
        private readonly IAuditService _auditService;
        private readonly IAuthorizationManager _authorizationManager;

        public RolePermissionGroupService(
            IApplicationDbContext context,
            RoleManager<ApplicationRole> roleManager,
            IAuditService auditService,
            IAuthorizationManager authorizationManager)
        {
            _context = context;
            _roleManager = roleManager;
            _auditService = auditService;
            _authorizationManager = authorizationManager;
        }

        //================ GET =================

        public async Task<Result<RolePermissionGroupDto>>
            GetRolePermissionGroupsAsync(
                string roleId,
                CancellationToken cancellationToken = default)
        {
            var role = await _roleManager.Roles
                .AsNoTracking()
                .Where(x => x.Id == roleId)
                .Select(x => new
                {
                    x.Id,
                    x.Name
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (role is null)
                return Result<RolePermissionGroupDto>
                    .Failure("Role not found.");

            var keys = await _context.RolePermissionGroups
                .AsNoTracking()
                .Where(x => x.RoleId == roleId)
                .Select(x => x.PermissionGroup.Key)
                .OrderBy(x => x)
                .ToListAsync(cancellationToken);

            return Result<RolePermissionGroupDto>.Succeeded(
                new RolePermissionGroupDto
                {
                    RoleId = role.Id,
                    RoleName = role.Name!,
                    PermissionGroupKeys = keys
                });
        }

        //================ ADD =================

        public async Task<Result> AddPermissionGroupsAsync(
            AddRolePermissionGroupsDto dto,
            CancellationToken cancellationToken = default)
        {
            // Hoisted so the afterCommit cache invalidation (declared
            // outside the action lambda) can see the reconciliation
            // result of the committed attempt.
            var overlappingAssignments =
                new List<UserPermissionAssignment>();

            return await ExecuteInTransaction(
                async () =>
                {
                    var role = await _roleManager.Roles
                        .FirstOrDefaultAsync(
                            x => x.Id == dto.RoleId,
                            cancellationToken);

                    if (role is null)
                        return Result.Failure(
                            "Role not found.");

                    // SuperAdmin role links are seeded / portal-managed:
                    // never modified here, even by a SuperAdmin actor.
                    if (SuperAdminKeys.IsProtectedRoleName(role.Name))
                        return Result.Failure(
                            "SuperAdmin roles are managed by the SuperAdmin portal and their permission group links cannot be changed here.");

                    var keys = NormalizeKeys(
                        dto.PermissionGroupKeys);

                    if (keys.Count == 0)
                        return Result.Failure(
                            "At least one permission group is required.");

                    // Protected SuperAdmin groups are portal-managed
                    // (their role links are seeded, never edited here).
                    if (keys.Any(SuperAdminKeys.IsProtectedGroupKey))
                        return Result.Failure(
                            "SuperAdmin permission groups are managed by the SuperAdmin portal and cannot be linked to roles here.");

                    var groups = await _context.PermissionGroups
                        .Where(x => keys.Contains(x.Key))
                        .ToListAsync(cancellationToken);

                    if (groups.Count != keys.Count)
                        return Result.Failure(
                            "One or more permission groups are invalid.");

                    var existingKeys =
                        await _context.RolePermissionGroups
                            .Where(x =>
                                x.RoleId == dto.RoleId &&
                                keys.Contains(
                                    x.PermissionGroup.Key))
                            .Select(x =>
                                x.PermissionGroup.Key)
                            .ToListAsync(cancellationToken);

                    if (existingKeys.Count > 0)
                        return Result.Failure(
                            "One or more permission groups are already assigned to the role.");

                    var oldLinks =
                        await _context.RolePermissionGroups
                            .Where(x => x.RoleId == role.Id)
                            .Select(x => new
                            {
                                x.PermissionGroupId,
                                x.PermissionGroup.Key
                            })
                            .ToListAsync(cancellationToken);

                    var oldKeys = oldLinks
                        .Select(x => x.Key)
                        .ToList();

                    foreach (var group in groups)
                    {
                        _context.RolePermissionGroups.Add(
                            new RolePermissionGroupEntity
                            {
                                RoleId = role.Id,
                                PermissionGroupId = group.Id
                            });
                    }

                    var newKeys = oldKeys
                        .Concat(groups.Select(x => x.Key))
                        .Distinct(
                            StringComparer.OrdinalIgnoreCase)
                        .OrderBy(x => x)
                        .ToList();

                    // =====================================================
                    // Rule A: reconcile overlapping direct assignments
                    // for the role's final group set (old + new links).
                    // =====================================================

                    var finalGroupIds = oldLinks
                        .Select(x => x.PermissionGroupId)
                        .Concat(groups.Select(x => x.Id))
                        .Distinct()
                        .ToList();

                    var overlapping =
                        await FindOverlappingDirectAssignmentsAsync(
                            role.Id,
                            finalGroupIds,
                            cancellationToken);

                    overlappingAssignments.Clear();
                    overlappingAssignments.AddRange(overlapping);

                    if (overlappingAssignments.Count > 0)
                    {
                        _context.UserPermissionAssignments
                            .RemoveRange(
                                overlappingAssignments);
                    }

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(RolePermissionGroup),
                        role.Id,
                        new
                        {
                            PermissionGroups = oldKeys
                        },
                        new
                        {
                            PermissionGroups = newKeys
                        },
                        cancellationToken: cancellationToken);

                    await LogAutoRemovalsAsync(
                        role.Id,
                        overlappingAssignments,
                        cancellationToken);

                    return Result.Succeeded(
                        "Permission groups assigned successfully.");
                },
                cancellationToken,
                afterCommit: async () =>
                {
                    await _authorizationManager
                        .ClearRoleUsersPermissionsCacheAsync(
                            dto.RoleId,
                            cancellationToken);

                    var affectedUserIds = overlappingAssignments
                        .Select(x => x.UserId)
                        .Distinct()
                        .ToList();

                    if (affectedUserIds.Count > 0)
                    {
                        await _authorizationManager
                            .ClearUsersPermissionsCacheAsync(
                                affectedUserIds);
                    }
                });
        }

        //================ REPLACE =================

        public async Task<Result> ReplacePermissionGroupsAsync(
            UpdateRolePermissionGroupsDto dto,
            CancellationToken cancellationToken = default)
        {
            // Hoisted so the afterCommit cache invalidation (declared
            // outside the action lambda) can see the reconciliation
            // result of the committed attempt.
            var overlappingAssignments =
                new List<UserPermissionAssignment>();

            return await ExecuteInTransaction(
                async () =>
                {
                    var role = await _roleManager.Roles
                        .FirstOrDefaultAsync(
                            x => x.Id == dto.RoleId,
                            cancellationToken);

                    if (role is null)
                        return Result.Failure(
                            "Role not found.");

                    // SuperAdmin role links are seeded / portal-managed:
                    // never modified here, even by a SuperAdmin actor.
                    if (SuperAdminKeys.IsProtectedRoleName(role.Name))
                        return Result.Failure(
                            "SuperAdmin roles are managed by the SuperAdmin portal and their permission group links cannot be changed here.");

                    var keys = NormalizeKeys(
                        dto.PermissionGroupKeys);

                    // Protected SuperAdmin groups are portal-managed.
                    if (keys.Any(SuperAdminKeys.IsProtectedGroupKey))
                        return Result.Failure(
                            "SuperAdmin permission groups are managed by the SuperAdmin portal and cannot be linked to roles here.");

                    var groups = await _context.PermissionGroups
                        .Where(x => keys.Contains(x.Key))
                        .ToListAsync(cancellationToken);

                    if (groups.Count != keys.Count)
                        return Result.Failure(
                            "One or more permission groups are invalid.");

                    var oldLinks =
                        await _context.RolePermissionGroups
                            .Include(x => x.PermissionGroup)
                            .Where(x => x.RoleId == role.Id)
                            .ToListAsync(cancellationToken);

                    var oldKeys = oldLinks
                        .Select(x => x.PermissionGroup.Key)
                        .OrderBy(x => x)
                        .ToList();

                    // Existing portal-managed links are never replaced here.
                    if (oldKeys.Any(SuperAdminKeys.IsProtectedGroupKey))
                        return Result.Failure(
                            "This role has SuperAdmin permission group links that are managed by the SuperAdmin portal.");

                    _context.RolePermissionGroups
                        .RemoveRange(oldLinks);

                    foreach (var group in groups)
                    {
                        _context.RolePermissionGroups.Add(
                            new RolePermissionGroupEntity
                            {
                                RoleId = role.Id,
                                PermissionGroupId = group.Id
                            });
                    }

                    var newKeys = groups
                        .Select(x => x.Key)
                        .OrderBy(x => x)
                        .ToList();

                    // =====================================================
                    // Rule A: reconcile overlapping direct assignments
                    // for the role's final group set. Covers legacy
                    // overlaps too, since the whole set is re-linked.
                    // =====================================================

                    var finalGroupIds = groups
                        .Select(x => x.Id)
                        .ToList();

                    var overlapping =
                        await FindOverlappingDirectAssignmentsAsync(
                            role.Id,
                            finalGroupIds,
                            cancellationToken);

                    overlappingAssignments.Clear();
                    overlappingAssignments.AddRange(overlapping);

                    if (overlappingAssignments.Count > 0)
                    {
                        _context.UserPermissionAssignments
                            .RemoveRange(
                                overlappingAssignments);
                    }

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(RolePermissionGroup),
                        role.Id,
                        new
                        {
                            PermissionGroups = oldKeys
                        },
                        new
                        {
                            PermissionGroups = newKeys
                        },
                        cancellationToken: cancellationToken);

                    await LogAutoRemovalsAsync(
                        role.Id,
                        overlappingAssignments,
                        cancellationToken);

                    return Result.Succeeded(
                        "Role permission groups replaced successfully.");
                },
                cancellationToken,
                afterCommit: async () =>
                {
                    await _authorizationManager
                        .ClearRoleUsersPermissionsCacheAsync(
                            dto.RoleId,
                            cancellationToken);

                    var affectedUserIds = overlappingAssignments
                        .Select(x => x.UserId)
                        .Distinct()
                        .ToList();

                    if (affectedUserIds.Count > 0)
                    {
                        await _authorizationManager
                            .ClearUsersPermissionsCacheAsync(
                                affectedUserIds);
                    }
                });
        }

        //================ REMOVE ONE =================

        public async Task<Result> RemovePermissionGroupAsync(
            RemoveRolePermissionGroupDto dto,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteInTransaction(
                async () =>
                {
                    var role = await _roleManager.Roles
                        .FirstOrDefaultAsync(
                            x => x.Id == dto.RoleId,
                            cancellationToken);

                    if (role is null)
                        return Result.Failure(
                            "Role not found.");

                    // SuperAdmin role links are seeded / portal-managed:
                    // never modified here, even by a SuperAdmin actor.
                    if (SuperAdminKeys.IsProtectedRoleName(role.Name))
                        return Result.Failure(
                            "SuperAdmin roles are managed by the SuperAdmin portal and their permission group links cannot be changed here.");

                    var key =
                        dto.PermissionGroupKey.Trim();

                    // Protected SuperAdmin groups are portal-managed.
                    if (SuperAdminKeys.IsProtectedGroupKey(key))
                        return Result.Failure(
                            "SuperAdmin permission groups are managed by the SuperAdmin portal and cannot be unlinked from roles here.");

                    var link =
                        await _context.RolePermissionGroups
                            .Include(x => x.PermissionGroup)
                            .FirstOrDefaultAsync(
                                x =>
                                    x.RoleId == dto.RoleId &&
                                    x.PermissionGroup.Key == key,
                                cancellationToken);

                    if (link is null)
                        return Result.Failure(
                            "Permission group is not assigned to the role.");

                    var oldKeys =
                        await _context.RolePermissionGroups
                            .Where(x => x.RoleId == role.Id)
                            .Select(x =>
                                x.PermissionGroup.Key)
                            .ToListAsync(cancellationToken);

                    _context.RolePermissionGroups
                        .Remove(link);

                    var newKeys = oldKeys
                        .Where(x =>
                            !x.Equals(
                                key,
                                StringComparison.OrdinalIgnoreCase))
                        .OrderBy(x => x)
                        .ToList();

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(RolePermissionGroup),
                        role.Id,
                        new
                        {
                            PermissionGroups = oldKeys
                        },
                        new
                        {
                            PermissionGroups = newKeys
                        },
                        cancellationToken: cancellationToken);

                    return Result.Succeeded(
                        "Permission group removed successfully.");
                },
                cancellationToken,
                afterCommit: () =>
                    _authorizationManager
                        .ClearRoleUsersPermissionsCacheAsync(
                            dto.RoleId,
                            cancellationToken));
        }

        //================ REMOVE ALL =================

        public async Task<Result> RemoveAllPermissionGroupsAsync(
            string roleId,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteInTransaction(
                async () =>
                {
                    var role = await _roleManager.Roles
                        .FirstOrDefaultAsync(
                            x => x.Id == roleId,
                            cancellationToken);

                    if (role is null)
                        return Result.Failure(
                            "Role not found.");

                    // SuperAdmin role links are seeded / portal-managed:
                    // never modified here, even by a SuperAdmin actor.
                    if (SuperAdminKeys.IsProtectedRoleName(role.Name))
                        return Result.Failure(
                            "SuperAdmin roles are managed by the SuperAdmin portal and their permission group links cannot be changed here.");

                    var links =
                        await _context.RolePermissionGroups
                            .Include(x => x.PermissionGroup)
                            .Where(x => x.RoleId == roleId)
                            .ToListAsync(cancellationToken);

                    if (links.Count == 0)
                        return Result.Succeeded(
                            "Role has no permission groups.");

                    // Existing portal-managed links are never removed here.
                    if (links.Any(x =>
                            SuperAdminKeys.IsProtectedGroupKey(
                                x.PermissionGroup.Key)))
                        return Result.Failure(
                            "This role has SuperAdmin permission group links that are managed by the SuperAdmin portal.");

                    var oldKeys = links
                        .Select(x => x.PermissionGroup.Key)
                        .OrderBy(x => x)
                        .ToList();

                    _context.RolePermissionGroups
                        .RemoveRange(links);

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(RolePermissionGroup),
                        role.Id,
                        new
                        {
                            PermissionGroups = oldKeys
                        },
                        new
                        {
                            PermissionGroups =
                                Array.Empty<string>()
                        },
                        cancellationToken: cancellationToken);

                    return Result.Succeeded(
                        "All permission groups removed successfully.");
                },
                cancellationToken,
                afterCommit: () =>
                    _authorizationManager
                        .ClearRoleUsersPermissionsCacheAsync(
                            roleId,
                            cancellationToken));
        }

        //================ HELPERS =================

        private static List<string> NormalizeKeys(
            IEnumerable<string>? keys)
        {
            return (keys ?? Enumerable.Empty<string>())
                .Where(x =>
                    !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Runs the mutation inside one transaction that also holds the
        // shared authorization lock (AuthorizationMutationLock), so role
        // group linking is mutually exclusive with direct assignment and
        // role assignment across service boundaries and instances.
        // Cache invalidation runs only after a successful commit and
        // never fails the committed operation. Transient lock timeouts /
        // deadlocks are retried with a bounded budget; the change tracker
        // is cleared between attempts so a rolled-back attempt leaves no
        // pending state.
        private async Task<Result> ExecuteInTransaction(
            Func<Task<Result>> action,
            CancellationToken cancellationToken,
            Func<Task>? afterCommit = null)
        {
            var strategy =
                _context.Database
                    .CreateExecutionStrategy();

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await strategy.ExecuteAsync(
                        async () =>
                        {
                            await using var transaction =
                                await _context.Database
                                    .BeginTransactionAsync(
                                        cancellationToken);

                            Result result;

                            try
                            {
                                await AuthorizationMutationLock
                                    .AcquireAsync(
                                        _context,
                                        cancellationToken);

                                result = await action();

                                if (!result.Success)
                                {
                                    await transaction.RollbackAsync(
                                        cancellationToken);

                                    return result;
                                }

                                await _context.SaveChangesAsync(
                                    cancellationToken);

                                await transaction.CommitAsync(
                                    cancellationToken);
                            }
                            catch
                            {
                                await transaction.RollbackAsync(
                                    cancellationToken);

                                throw;
                            }

                            if (afterCommit is not null)
                            {
                                try
                                {
                                    await afterCommit();
                                }
                                catch
                                {
                                    // A committed authorization change
                                    // must never be reported as failed
                                    // because an in-memory cache clear
                                    // threw; the cache TTL bounds any
                                    // staleness.
                                }
                            }

                            return result;
                        });
                }
                catch (AuthorizationMutationLockException)
                    when (attempt <
                        AuthorizationMutationLock.MaxAttempts)
                {
                    _context.ClearChangeTracker();
                    await Task.Delay(
                        AuthorizationMutationLock
                            .GetRetryDelayMilliseconds(attempt),
                        cancellationToken);
                }
                catch (AuthorizationMutationLockException)
                {
                    return Result.Failure(
                        "The authorization operation could not be completed due to concurrent activity. Please retry.");
                }
                catch (Exception ex)
                    when (attempt <
                            AuthorizationMutationLock.MaxAttempts &&
                        AuthorizationMutationLock
                            .IsTransientAuthorizationError(ex))
                {
                    _context.ClearChangeTracker();
                    await Task.Delay(
                        AuthorizationMutationLock
                            .GetRetryDelayMilliseconds(attempt),
                        cancellationToken);
                }
            }
        }

        // Rule A reconciliation: users holding this role must not keep
        // direct UserPermissionAssignment rows for any group in the
        // role's (final) group set - the role link alone grants them.
        // Overlapping rows are permanently removed (Option A) and
        // recorded as one batched AutoRemovePermissionGroup audit
        // entry. Protected SuperAdmin group keys can never appear in
        // the role set (rejected above), so no extra key filter is
        // needed here.
        private async Task<List<UserPermissionAssignment>>
            FindOverlappingDirectAssignmentsAsync(
                string roleId,
                IReadOnlyCollection<int> groupIds,
                CancellationToken cancellationToken)
        {
            if (groupIds.Count == 0)
                return [];

            return await (
                from userRole in _context.UserRoles
                    .Where(x => x.RoleId == roleId)
                join assignment in _context.UserPermissionAssignments
                    on userRole.UserId equals assignment.UserId
                where groupIds.Contains(assignment.PermissionGroupId)
                select assignment)
                .ToListAsync(cancellationToken);
        }

        private async Task LogAutoRemovalsAsync(
            string roleId,
            IReadOnlyCollection<UserPermissionAssignment>
                removedAssignments,
            CancellationToken cancellationToken)
        {
            if (removedAssignments.Count == 0)
                return;

            await _auditService.LogAsync(
                AuditActions.AutoRemovePermissionGroup,
                nameof(UserPermissionAssignment),
                roleId,
                new
                {
                    RemovedAssignments =
                        removedAssignments
                            .Select(x => new
                            {
                                x.UserId,
                                x.PermissionGroupId
                            })
                            .ToList()
                },
                null,
                cancellationToken);
        }
    }
}
