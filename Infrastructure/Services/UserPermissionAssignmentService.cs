using MicroERP.Application.Authorization.Concurrency;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.UserPermissions.DTOs;
using MicroERP.Application.Features.Authorization.UserPermissions.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Infrastructure.Services;

public class UserPermissionAssignmentService
    : IUserPermissionAssignmentService
{
    private readonly IApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuthorizationManager _authorizationManager;
    private readonly IAuditService _auditService;
    private readonly ICurrentUserService _currentUserService;
    private readonly ISuperAdminResolver _superAdminResolver;

    public UserPermissionAssignmentService(
        IApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IAuthorizationManager authorizationManager,
        IAuditService auditService,
        ICurrentUserService currentUserService,
        ISuperAdminResolver superAdminResolver)
    {
        _context = context;
        _userManager = userManager;
        _authorizationManager = authorizationManager;
        _auditService = auditService;
        _currentUserService = currentUserService;
        _superAdminResolver = superAdminResolver;
    }



    public async Task<Result<List<string>>> GetUserPermissionGroupsAsync(
    string userId,
    CancellationToken cancellationToken = default)
    {
        var exists = await _userManager.Users
            .AnyAsync(
                x => x.Id == userId,
                cancellationToken);

        if (!exists)
        {
            return Result<List<string>>
                .Failure("User not found.");
        }

        var groups = await _context.UserPermissionAssignments
            .Where(x => x.UserId == userId)
            .Select(x => x.PermissionGroup.Key)
            .ToListAsync(cancellationToken);

        return Result<List<string>>
            .Succeeded(groups);
    }
    public async Task<Result> AddPermissionGroupsAsync(
    AddUserPermissionGroupsDto dto,
    CancellationToken cancellationToken = default)
{
    return await ExecuteInTransaction(async () =>
    {
        // =========================================================
        // Validate User
        // =========================================================

        var userExists = await _userManager.Users
            .AnyAsync(
                x => x.Id == dto.UserId,
                cancellationToken);

        if (!userExists)
            return Result.Failure("User not found.");

        // =========================================================
        // Normalize Permission Group Keys
        // =========================================================

        var keys = dto.PermissionGroupKeys
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keys.Count == 0)
            return Result.Failure(
                "At least one permission group is required.");

        // =========================================================
        // Get Permission Groups
        // =========================================================

        var groups = await _context.PermissionGroups
            .Where(x => keys.Contains(x.Key))
            .ToListAsync(cancellationToken);

        if (groups.Count != keys.Count)
            return Result.Failure(
                "One or more permission groups are invalid.");
        var validationResult =
       await ValidatePermissionGroupsAsync(
           dto.PermissionGroupKeys,
           PermissionGroupOperation.Add,
           cancellationToken);

        if (!validationResult.Success)
            return validationResult;

        // =========================================================
        // Check Existing Assignments
        // =========================================================

        var groupIds = groups
            .Select(x => x.Id)
            .ToList();

        var existingGroupIds = await _context
            .UserPermissionAssignments
            .Where(x =>
                x.UserId == dto.UserId &&
                groupIds.Contains(x.PermissionGroupId))
            .Select(x => x.PermissionGroupId)
            .ToListAsync(cancellationToken);

        if (existingGroupIds.Count > 0)
        {
            var existingGroups = groups
                .Where(x => existingGroupIds.Contains(x.Id))
                .Select(x => x.Key)
                .ToList();

            return Result.Failure(
                $"Permission groups already assigned: " +
                $"{string.Join(", ", existingGroups)}.");
        }

        // =========================================================
        // Rule C: reject groups already inherited through any of the
        // target user's assigned Roles. Role-Group links are never
        // removed to make a direct assignment succeed.
        // =========================================================

        var inheritedGroupIds =
            await GetInheritedPermissionGroupIdsAsync(
                dto.UserId,
                cancellationToken);

        var inheritedConflict = RejectInheritedGroups(
            groups,
            inheritedGroupIds);

        if (!inheritedConflict.Success)
            return inheritedConflict;

        // =========================================================
        // Add Assignments
        // =========================================================

        _context.UserPermissionAssignments.AddRange(
            groups.Select(x =>
                new UserPermissionAssignment
                {
                    UserId = dto.UserId,
                    PermissionGroupId = x.Id
                }));

        // =========================================================
        // Audit
        // =========================================================

        await _auditService.LogAsync(
            AuditActions.AssignPermissionGroup,
            nameof(ApplicationUser),
            dto.UserId,
            null,
            new
            {
                PermissionGroups = groups
                    .Select(x => x.Key)
                    .ToList()
            },
            cancellationToken);

        // =========================================================
        // Cache invalidation runs after a successful commit
        // (afterCommit below), never inside the transaction.
        // =========================================================

        return Result.Succeeded(
            "Permission groups added successfully.");

    }, cancellationToken,
    afterCommit: () =>
        _authorizationManager
            .ClearUserPermissionsCacheAsync(dto.UserId));
}   
    public async Task<Result> ReplacePermissionGroupsAsync(
    UpdateUserPermissionGroupsDto dto,
    CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(async () =>
        {
            // =========================================================
            // Validate User
            // =========================================================

            var userExists = await _userManager.Users
                .AnyAsync(
                    x => x.Id == dto.UserId,
                    cancellationToken);

            if (!userExists)
                return Result.Failure("User not found.");

            // =========================================================
            // Normalize Permission Group Keys
            // =========================================================

            var keys = dto.PermissionGroupKeys
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // =========================================================
            // Employee Permission Group is mandatory
            // =========================================================

            var groups = await _context.PermissionGroups
                .Where(x => keys.Contains(x.Key))
                .ToListAsync(cancellationToken);

            if (groups.Count != keys.Count)
            {
                return Result.Failure(
                    "One or more permission groups are invalid.");
            }

            // =========================================================
            // Rule C: groups inherited through the target user's
            // assigned Roles. A required group satisfied by inheritance
            // does not need a direct row; requesting it directly is a
            // conflict.
            // =========================================================

            var inheritedGroupIds =
                await GetInheritedPermissionGroupIdsAsync(
                    dto.UserId,
                    cancellationToken);

            var requiredGroups = await _context.PermissionGroups
                .Where(x => x.IsRequired)
                .Select(x => new { x.Id, x.Key })
                .ToListAsync(cancellationToken);

            var requestedGroupIds = groups
                .Select(x => x.Id)
                .ToHashSet();

            var missingRequiredGroups = requiredGroups
                .Where(required =>
                    !requestedGroupIds.Contains(required.Id) &&
                    !inheritedGroupIds.Contains(required.Id))
                .Select(required => required.Key)
                .ToList();

            if (missingRequiredGroups.Count > 0)
            {
                return Result.Failure(
                    "One or more required permission groups are missing.");
            }

            var inheritedConflict = RejectInheritedGroups(
                groups,
                inheritedGroupIds);

            if (!inheritedConflict.Success)
                return inheritedConflict;

            // =========================================================
            // Validate Permission Groups
            // =========================================================

            var validationResult =
       await ValidatePermissionGroupsAsync(
           dto.PermissionGroupKeys,
           PermissionGroupOperation.Replace,
           cancellationToken);

            if (!validationResult.Success)
                return validationResult;

            // =========================================================
            // Get old permission groups before deleting them
            // (portal-managed SuperAdmin groups are preserved)
            // =========================================================

            var oldAssignments = await _context.UserPermissionAssignments
                .Where(x => x.UserId == dto.UserId)
                .Select(x => new
                {
                    Assignment = x,
                    Key = x.PermissionGroup.Key
                })
                .ToListAsync(cancellationToken);

            var oldGroups = oldAssignments
                .Select(x => x.Key)
                .ToList();

            // =========================================================
            // Remove old assignments (except portal-managed groups)
            // =========================================================

            var removableAssignments = oldAssignments
                .Where(x => !SuperAdminKeys.IsProtectedGroupKey(x.Key))
                .Select(x => x.Assignment)
                .ToList();

            if (removableAssignments.Count > 0)
            {
                _context.UserPermissionAssignments
                    .RemoveRange(removableAssignments);
            }

            // =========================================================
            // Add new assignments
            // =========================================================

            _context.UserPermissionAssignments.AddRange(
                groups.Select(x =>
                    new UserPermissionAssignment
                    {
                        UserId = dto.UserId,
                        PermissionGroupId = x.Id
                    }));

            // =========================================================
            // New groups for audit
            // =========================================================

            var newGroups = groups
                .Select(x => x.Key)
                .ToList();

            // =========================================================
            // Audit
            // =========================================================

            await _auditService.LogAsync(
                AuditActions.ReplacePermissionGroup,
                nameof(ApplicationUser),
                dto.UserId,
                new
                {
                    PermissionGroups = oldGroups
                },
                new
                {
                    PermissionGroups = newGroups
                },
                cancellationToken);

            // =========================================================
            // Cache invalidation runs after a successful commit
            // (afterCommit below), never inside the transaction.
            // =========================================================

            return Result.Succeeded(
                "User permission groups updated successfully.");
        }, cancellationToken,
        afterCommit: () =>
            _authorizationManager
                .ClearUserPermissionsCacheAsync(dto.UserId));
    }
    public async Task<Result> RemovePermissionGroupFromUserAsync(
     RemoveUserPermissionGroupDto dto,
     CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(async () =>
        {
            var key = dto.PermissionGroupKey.Trim();

            var assignment = await _context.UserPermissionAssignments
                .Include(x => x.PermissionGroup)
                .FirstOrDefaultAsync(
                    x =>
                        x.UserId == dto.UserId &&
                        x.PermissionGroup.Key == key,
                    cancellationToken);

            if (assignment is null)
            {
                return Result.Failure(
                    "Permission group is not assigned to this user.");
            }

            if (assignment.PermissionGroup.IsRequired)
            {
                return Result.Failure(
                    $"Permission group '{assignment.PermissionGroup.Name}' " +
                    "is required and cannot be removed from users.");
            }

            var validationResult =
                await ValidatePermissionGroupsAsync(
                    [key],
                    PermissionGroupOperation.Remove,
                    cancellationToken);

            if (!validationResult.Success)
                return validationResult;

            var oldValues = new
            {
                assignment.UserId,
                PermissionGroup = assignment.PermissionGroup.Key
            };

            _context.UserPermissionAssignments.Remove(assignment);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(UserPermissionAssignment),
                $"{assignment.UserId}-{assignment.PermissionGroup.Key}",
                oldValues,
                null,
                cancellationToken);

            return Result.Succeeded(
                "Permission group removed successfully.");

        }, cancellationToken,
        afterCommit: () =>
            _authorizationManager
                .ClearUserPermissionsCacheAsync(dto.UserId));
    }

    public async Task<Result> RemoveAllOptionalPermissionGroupsAsync(
    string userId,
    CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(async () =>
        {
            var userExists = await _userManager.Users
                .AnyAsync(
                    x => x.Id == userId,
                    cancellationToken);

            if (!userExists)
            {
                return Result.Failure(
                    "User not found.");
            }

            // =========================================================
            // Operation permission: EVERY actor (SuperAdmin included)
            // must hold RolePermission.UserPermissionGroup.Delete.
            // Runs before any ownership bypass and before any
            // deletion. Mirrors the single-removal path and the
            // endpoint [Authorize] policy.
            // =========================================================

            var actorId = _currentUserService.UserId;

            if (string.IsNullOrWhiteSpace(actorId))
                return Result.Failure(
                    "Unable to resolve the current user.");

            var actorPermissions =
                await _authorizationManager.GetPermissionsByUserAsync(
                    actorId);

            if (!actorPermissions.Contains(
                    RolePermissionPermissions.UserPermissionGroup.Delete,
                    StringComparer.OrdinalIgnoreCase))
                return Result.Failure(
                    "You do not have permission to remove permission groups.");

            var assignments = await _context.UserPermissionAssignments
                .Include(x => x.PermissionGroup)
                .Where(x => x.UserId == userId)
                .ToListAsync(cancellationToken);

            if (assignments.Count == 0)
            {
                return Result.Succeeded(
                    "User has no permission groups.");
            }

            var removableAssignments = assignments
                .Where(x =>
                    !x.PermissionGroup.IsRequired &&
                    !SuperAdminKeys.IsProtectedGroupKey(
                        x.PermissionGroup.Key))
                .ToList();

            if (removableAssignments.Count == 0)
            {
                return Result.Succeeded(
                    "No optional permission groups to remove.");
            }

            // =========================================================
            // Ownership rule for bulk removal (mirrors
            // RemovePermissionGroupFromUserAsync ->
            // ValidatePermissionGroupsAsync): direct
            // UserPermissionAssignment membership OR role-derived
            // membership (UserRoles -> RolePermissionGroups). Generic
            // effective permissions never count as ownership. A
            // SuperAdmin bypasses ONLY this ownership requirement (the
            // Delete permission check above still applies). When even
            // one targeted group is not owned through either source,
            // the whole operation is rejected BEFORE any deletion (no
            // partial removal). Required and protected groups are
            // already excluded from removableAssignments above.
            // =========================================================

            if (!await IsCurrentUserSuperAdminAsync())
            {
                var ownedGroupKeys =
                    await GetCurrentUserOwnedGroupKeysAsync(
                        cancellationToken);

                var notOwnedGroupKeys = removableAssignments
                    .Select(x => x.PermissionGroup.Key)
                    .Where(key =>
                        !ownedGroupKeys.Any(owned =>
                            string.Equals(
                                owned,
                                key,
                                StringComparison.OrdinalIgnoreCase)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (notOwnedGroupKeys.Count > 0)
                {
                    return Result.Failure(
                        "You are not allowed to remove these permission groups: " +
                        string.Join(", ", notOwnedGroupKeys) + ".");
                }
            }

            var oldValues = new
            {
                UserId = userId,
                PermissionGroups = removableAssignments
                    .Select(x => x.PermissionGroup.Key)
                    .ToList()
            };

            _context.UserPermissionAssignments.RemoveRange(
                removableAssignments);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(UserPermissionAssignment),
                userId,
                oldValues,
                null,
                cancellationToken);

            return Result.Succeeded(
                "All optional permission groups were removed successfully.");

        }, cancellationToken,
        afterCommit: () =>
            _authorizationManager
                .ClearUserPermissionsCacheAsync(userId));
    }

    //================== HELPERS =========================

    // Runs the mutation inside one transaction that also holds the
    // shared authorization lock (AuthorizationMutationLock), so direct
    // group assignment, role assignment, and role-group linking are
    // mutually exclusive across service boundaries and instances.
    // Cache invalidation runs only after a successful commit and never
    // fails the committed operation. Transient lock timeouts/deadlocks
    // are retried with a bounded budget; the change tracker is cleared
    // between attempts so a rolled-back attempt leaves no pending state.
    private async Task<Result> ExecuteInTransaction(
    Func<Task<Result>> action,
    CancellationToken cancellationToken = default,
    Func<Task>? afterCommit = null)
    {
        var strategy = _context.Database
            .CreateExecutionStrategy();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await strategy.ExecuteAsync(async () =>
                {
                    await using var transaction =
                        await _context.Database
                            .BeginTransactionAsync(cancellationToken);

                    Result result;

                    try
                    {
                        await AuthorizationMutationLock
                            .AcquireAsync(_context, cancellationToken);

                        result = await action();

                        if (!result.Success)
                        {
                            await transaction.RollbackAsync(cancellationToken);
                            return result;
                        }

                        await _context.SaveChangesAsync(cancellationToken);

                        await transaction.CommitAsync(cancellationToken);
                    }
                    catch
                    {
                        await transaction.RollbackAsync(cancellationToken);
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
                            // A committed authorization change must never
                            // be reported as failed because an in-memory
                            // cache clear threw; the cache TTL bounds any
                            // staleness.
                        }
                    }

                    return result;
                });
            }
            catch (AuthorizationMutationLockException)
                when (attempt < AuthorizationMutationLock.MaxAttempts)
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
                when (attempt < AuthorizationMutationLock.MaxAttempts &&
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

    // Rule C: the target user's assigned Roles -> linked Permission
    // Groups. Direct assignment of an inherited group is rejected;
    // Role-Group links are never modified here.
    private async Task<HashSet<int>> GetInheritedPermissionGroupIdsAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var inheritedIds = await (
            from userRole in _context.UserRoles
                .Where(x => x.UserId == userId)
            join roleGroup in _context.RolePermissionGroups
                on userRole.RoleId equals roleGroup.RoleId
            select roleGroup.PermissionGroupId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return inheritedIds.ToHashSet();
    }

    private static Result RejectInheritedGroups(
        IEnumerable<PermissionGroup> requestedGroups,
        IReadOnlySet<int> inheritedGroupIds)
    {
        var conflicts = requestedGroups
            .Where(x => inheritedGroupIds.Contains(x.Id))
            .Select(x => x.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (conflicts.Count == 0)
            return Result.Succeeded();

        return Result.Failure(
            $"Permission group(s) already inherited through the user's assigned roles: " +
            $"{string.Join(", ", conflicts)}. Direct assignment is not allowed.");
    }

    private async Task<List<string>> GetCurrentUserPermissionGroupKeysAsync(
     CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(userId))
            return [];

        return await _context.UserPermissionAssignments
            .Where(x => x.UserId == userId)
            .Select(x => x.PermissionGroup.Key)
            .ToListAsync(cancellationToken);
    }

    // Removal ownership = direct UserPermissionAssignment membership OR
    // role-derived membership (UserRoles -> RolePermissionGroups ->
    // PermissionGroups). Generic effective permissions and unrelated
    // permission grants never count as ownership. Used only by the two
    // removal paths; Add/Replace keep the direct-membership rule.
    private async Task<List<string>> GetCurrentUserOwnedGroupKeysAsync(
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(userId))
            return [];

        var directKeys =
            await GetCurrentUserPermissionGroupKeysAsync(
                cancellationToken);

        var inheritedIds =
            await GetInheritedPermissionGroupIdsAsync(
                userId,
                cancellationToken);

        if (inheritedIds.Count == 0)
            return directKeys;

        var inheritedIdList = inheritedIds.ToList();

        var inheritedKeys =
            await _context.PermissionGroups
                .Where(x => inheritedIdList.Contains(x.Id))
                .Select(x => x.Key)
                .ToListAsync(cancellationToken);

        return directKeys
            .Concat(inheritedKeys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<bool> IsCurrentUserSuperAdminAsync()
    {
        var userId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(userId))
            return false;

        return await _superAdminResolver.IsSuperAdminAsync(userId);
    }

    private async Task<Result> ValidatePermissionGroupsAsync(
    IEnumerable<string> permissionGroupKeys,
    PermissionGroupOperation operation,
    CancellationToken cancellationToken)
    {
        var requestedKeys = permissionGroupKeys
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (requestedKeys.Count == 0)
        {
            return Result.Failure(
                operation switch
                {
                    PermissionGroupOperation.Add =>
                        "At least one permission group is required for addition.",

                    PermissionGroupOperation.Replace =>
                        "At least one permission group is required for replacement.",

                    PermissionGroupOperation.Remove =>
                        "Permission group is required for removal.",

                    _ =>
                        "Permission group is required."
                });
        }

        // =========================================================
        // Protected SuperAdmin groups are portal-managed only
        // (rejected before any bypass, including SuperAdmin).
        // =========================================================

        var protectedKeys = requestedKeys
            .Where(SuperAdminKeys.IsProtectedGroupKey)
            .ToList();

        if (protectedKeys.Count > 0)
        {
            return Result.Failure(
                "Permission group(s) managed by the SuperAdmin portal cannot be changed here: " +
                string.Join(", ", protectedKeys) + ".");
        }

        // =========================================================
        // E2 assignment authorization: the actor must hold the
        // operation permission for Add (AssignUsers) and Remove
        // (Delete). This runs after the protected group guard and
        // before the SuperAdmin ownership bypass, so the bypass never
        // covers this requirement (a SuperAdmin still needs the
        // permission) and protected SuperAdmin groups are rejected
        // first. Replace keeps its existing behavior.
        // =========================================================

        if (operation is PermissionGroupOperation.Add
            or PermissionGroupOperation.Remove)
        {
            var actorId = _currentUserService.UserId;

            if (string.IsNullOrWhiteSpace(actorId))
                return Result.Failure(
                    "Unable to resolve the current user.");

            var actorPermissions =
                await _authorizationManager.GetPermissionsByUserAsync(
                    actorId);

            var requiredPermission =
                operation == PermissionGroupOperation.Add
                    ? RolePermissionPermissions.UserPermissionGroup.AssignUsers
                    : RolePermissionPermissions.UserPermissionGroup.Delete;

            if (!actorPermissions.Contains(
                    requiredPermission,
                    StringComparer.OrdinalIgnoreCase))
            {
                return Result.Failure(
                    operation == PermissionGroupOperation.Add
                        ? "You do not have permission to assign permission groups."
                        : "You do not have permission to remove permission groups.");
            }
        }

        // SuperAdmin يستطيع إدارة جميع Permission Groups
        if (await IsCurrentUserSuperAdminAsync())
            return Result.Succeeded();

        // Removal ownership = direct membership OR role-derived
        // membership; Add/Replace keep the direct-membership rule.
        var currentUserGroups =
            operation == PermissionGroupOperation.Remove
                ? await GetCurrentUserOwnedGroupKeysAsync(
                    cancellationToken)
                : await GetCurrentUserPermissionGroupKeysAsync(
                    cancellationToken);

        var unauthorizedGroups = requestedKeys
            .Where(requested =>
                !currentUserGroups.Any(current =>
                    string.Equals(
                        current,
                        requested,
                        StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (unauthorizedGroups.Count == 0)
            return Result.Succeeded();

        var groupNames = string.Join(
            ", ",
            unauthorizedGroups);

        return operation switch
        {
            PermissionGroupOperation.Add =>
                Result.Failure(
                    $"You are not allowed to add these permission groups: {groupNames}."),

            PermissionGroupOperation.Replace =>
                Result.Failure(
                    $"You are not allowed to assign these permission groups during replacement: {groupNames}."),

            PermissionGroupOperation.Remove =>
                Result.Failure(
                    $"You are not allowed to remove these permission groups: {groupNames}."),

            _ =>
                Result.Failure(
                    $"You are not allowed to manage these permission groups: {groupNames}.")
        };
    }
}