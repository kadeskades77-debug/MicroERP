using MicroERP.Application.Authorization.Concurrency;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Roles.DTOs;
using MicroERP.Application.Features.Authorization.Roles.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Infrastructure.Services;

public class UserRoleService : IUserRoleService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IAuthorizationManager _authorizationManager;
    private readonly IAuditService _auditService;
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ISuperAdminResolver _superAdminResolver;

    public UserRoleService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IAuthorizationManager authorizationManager,
        IAuditService auditService,
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        ISuperAdminResolver superAdminResolver)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _authorizationManager = authorizationManager;
        _auditService = auditService;
        _context = context;
        _currentUserService = currentUserService;
        _superAdminResolver = superAdminResolver;
    }


    //================ GET USER ROLES =================

    public async Task<Result<List<UserRoleDto>>> GetUserRolesAsync(string userId,
        CancellationToken cancellationToken = default)
    {
        var userExists = await _userManager.Users
            .AnyAsync(
                x => x.Id == userId,
                cancellationToken);

        if (!userExists)
            return Result<List<UserRoleDto>>
                .Failure("User not found.");

        var roles = await _context.UserRoles
            .Where(x => x.UserId == userId)
            .Join(
                _roleManager.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new UserRoleDto
                {
                    Id = role.Id,
                    Name = role.Name!
                })
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return Result<List<UserRoleDto>>
            .Succeeded(roles);
    }


    //================ AVAILABLE ROLES =================

    public async Task<Result<List<RoleLookupDto>>> GetAvailableRolesAsync(
        CancellationToken cancellationToken = default)
    {
        var roles = await _context.Roles
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => new RoleLookupDto
            {
                Id = x.Id,
                Name = x.Name!
            })
            .ToListAsync(cancellationToken);

        return Result<List<RoleLookupDto>>
            .Succeeded(roles);
    }


    //================ ASSIGN =================

    public async Task<Result> AssignRolesAsync(string userId,
        AssignUserRolesDto dto,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(
            async () =>
            {
        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure("User not found.");

        var roleIds = dto.RoleIds
            .Distinct()
            .ToList();

        if (roleIds.Count == 0)
            return Result.Failure("At least one role is required.");

        var roles = await _roleManager.Roles
            .Where(x => roleIds.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (roles.Count != roleIds.Count)
            return Result.Failure("One or more roles are invalid.");

        // =========================================================
        // Protected roles are assigned/revoked only by the
        // SuperAdmin portal.
        // =========================================================

        var protectedRequestedRoles = roles
            .Where(x => SuperAdminKeys.IsProtectedRoleName(x.Name))
            .Select(x => x.Name!)
            .ToList();

        if (protectedRequestedRoles.Count > 0)
            return Result.Failure(
                "Role(s) managed by the SuperAdmin portal cannot be assigned here: " +
                string.Join(", ", protectedRequestedRoles) + ".");

        // =========================================================
        // E1 assignment authorization: ordinary actors need BOTH
        // (1) the assignment permission and (2) direct ownership of
        // every requested role (their own AspNetUserRoles row).
        // A SuperAdmin (shared resolver) bypasses only (2) and still
        // needs (1). The protected-role guard above is never
        // short-circuited by that bypass.
        // =========================================================

        var actorId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(actorId))
            return Result.Failure(
                "Unable to resolve the current user.");

        var actorPermissions =
            await _authorizationManager.GetPermissionsByUserAsync(
                actorId);

        if (!actorPermissions.Contains(
                RolePermissionPermissions.UserRole.AssignUsers,
                StringComparer.OrdinalIgnoreCase))
            return Result.Failure(
                "You do not have permission to assign roles.");

        var isSuperAdmin =
            await _superAdminResolver.IsSuperAdminAsync(
                actorId,
                cancellationToken);

        if (!isSuperAdmin)
        {
            var ownedRoleIds = await _context.UserRoles
                .Where(x => x.UserId == actorId)
                .Select(x => x.RoleId)
                .ToListAsync(cancellationToken);

            var ownedRoleIdsSet = ownedRoleIds.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

            var notOwnedRoleNames = roles
                .Where(x => !ownedRoleIdsSet.Contains(x.Id))
                .Select(x => x.Name!)
                .ToList();

            if (notOwnedRoleNames.Count > 0)
                return Result.Failure(
                    "You can only assign roles you personally hold: " +
                    string.Join(", ", notOwnedRoleNames) + ".");
        }

        var oldRoleNames =
            await _userManager.GetRolesAsync(user);

        var currentRoleNames =
            oldRoleNames.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

        var rolesToAdd = roles
            .Where(x =>
                !currentRoleNames.Contains(x.Name!))
            .ToList();

        if (rolesToAdd.Count == 0)
            return Result.Succeeded(
                "User already has the specified roles.");

        var roleNamesToAdd = rolesToAdd
            .Select(x => x.Name!)
            .ToList();

        var result =
            await _userManager.AddToRolesAsync(
                user,
                roleNamesToAdd);

        if (!result.Succeeded)
            return HandleIdentityResult(result);

        var newRoleNames =
            await _userManager.GetRolesAsync(user);

        // =========================================================
        // Rule B: remove the target user's direct rows that the
        // newly added roles now inherit (Option A permanent removal).
        // =========================================================

        var overlappingAssignments =
            await FindOverlappingDirectAssignmentsAsync(
                userId,
                rolesToAdd.Select(x => x.Id).ToList(),
                cancellationToken);

        if (overlappingAssignments.Count > 0)
        {
            _context.UserPermissionAssignments
                .RemoveRange(overlappingAssignments);
        }

        await _auditService.LogAsync(
            AuditActions.AssignRole,
            nameof(ApplicationUser),
            user.Id,
            new
            {
                Roles = oldRoleNames
            },
            new
            {
                Roles = newRoleNames
            },
            cancellationToken);

        await LogAutoRemovalsAsync(
            userId,
            overlappingAssignments,
            cancellationToken);

        // =========================================================
        // Cache invalidation runs after a successful commit
        // (afterCommit below), never inside the transaction.
        // =========================================================

        return Result.Succeeded(
            "Roles assigned successfully.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager
                    .ClearUserPermissionsCacheAsync(userId));
    }
    //================ REPLACE =================

    public async Task<Result> ReplaceRolesAsync(
        UpdateUserRolesDto dto,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(
            async () =>
            {
        var user = await _userManager.FindByIdAsync(dto.UserId);

        if (user is null)
            return Result.Failure("User not found.");

        var requestedRoleIds = dto.RoleIds
            .Distinct()
            .ToList();

        if (requestedRoleIds.Count == 0)
            return Result.Failure("At least one role is required.");

        var roles = await _roleManager.Roles
            .Where(x => requestedRoleIds.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (roles.Count != requestedRoleIds.Count)
            return Result.Failure(
                "One or more roles are invalid.");

        var oldRoleNames =
            await _userManager.GetRolesAsync(user);

        var currentRoleNames =
            oldRoleNames.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

        var requestedRoleNames = roles
            .Select(x => x.Name!)
            .ToHashSet(
                StringComparer.OrdinalIgnoreCase);

        var rolesToRemove = currentRoleNames
            .Except(requestedRoleNames)
            .ToList();

        var rolesToAdd = requestedRoleNames
            .Except(currentRoleNames)
            .ToList();

        // =========================================================
        // Protected roles are assigned/revoked only by the
        // SuperAdmin portal.
        // =========================================================

        var protectedToAdd = rolesToAdd
            .Where(SuperAdminKeys.IsProtectedRoleName)
            .ToList();

        if (protectedToAdd.Count > 0)
            return Result.Failure(
                "Role(s) managed by the SuperAdmin portal cannot be assigned here: " +
                string.Join(", ", protectedToAdd) + ".");

        var protectedToRemove = rolesToRemove
            .Where(x =>
                string.Equals(
                    x,
                    SuperAdminKeys.PromoterRole,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (protectedToRemove.Count > 0)
            return Result.Failure(
                "The SuperAdminPromoter role is managed by the SuperAdmin portal and cannot be removed here.");

        // The protected SuperAdmin role is revoked only by the portal,
        // for EVERY actor: the SuperAdmin ownership bypass below must
        // never bypass a protected-role restriction.
        if (rolesToRemove.Contains(
                SuperAdminKeys.Role,
                StringComparer.OrdinalIgnoreCase))
            return Result.Failure(
                "The SuperAdmin role is managed by the SuperAdmin portal and cannot be removed here.");

        // =========================================================
        // E1 assignment authorization (service level, mirrors
        // AssignRolesAsync): the protected-role guards above run
        // first and are never short-circuited by the SuperAdmin
        // bypass below.
        //  - EVERY actor (SuperAdmin included) must hold the
        //    operation permission RolePermission.UserRole.ReplaceRole.
        //  - A SuperAdmin (shared resolver) bypasses ONLY the
        //    exact-role ownership requirement for ordinary roles.
        //  - Ordinary actors must BOTH (1) hold the operation
        //    permission and (2) personally hold every affected role
        //    (added or removed).
        // =========================================================

        var actorId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(actorId))
            return Result.Failure(
                "Unable to resolve the current user.");

        var actorPermissions =
            await _authorizationManager.GetPermissionsByUserAsync(
                actorId);

        if (!actorPermissions.Contains(
                RolePermissionPermissions.UserRole.Replace,
                StringComparer.OrdinalIgnoreCase))
            return Result.Failure(
                "You do not have permission to replace roles.");

        var isSuperAdmin =
            await _superAdminResolver.IsSuperAdminAsync(
                actorId,
                cancellationToken);

        if (!isSuperAdmin)
        {
            var ownedRoleNames = await GetUserRoleNamesAsync(
                actorId,
                cancellationToken);

            var ownedRoleNamesSet = ownedRoleNames.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

            var notOwnedRoleNames = rolesToAdd
                .Concat(rolesToRemove)
                .Where(x => !ownedRoleNamesSet.Contains(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (notOwnedRoleNames.Count > 0)
                return Result.Failure(
                    "You can only replace roles you personally hold: " +
                    string.Join(", ", notOwnedRoleNames) + ".");
        }

        if (rolesToRemove.Count > 0)
        {
            if (rolesToRemove.Contains(
                SystemRoles.SuperAdmin,
                StringComparer.OrdinalIgnoreCase))
            {
                var superAdminCount =
                    await _userManager.GetUsersInRoleAsync(
                        SystemRoles.SuperAdmin);

                if (superAdminCount.Count <= 1)
                    return Result.Failure(
                        "Cannot remove the SuperAdmin role from the last SuperAdmin user.");
            }

            var removeResult =
                await _userManager.RemoveFromRolesAsync(
                    user,
                    rolesToRemove);

            if (!removeResult.Succeeded)
                return HandleIdentityResult(removeResult);
        }

        if (rolesToAdd.Count > 0)
        {
            var addResult =
                await _userManager.AddToRolesAsync(
                    user,
                    rolesToAdd);

            if (!addResult.Succeeded)
                return HandleIdentityResult(addResult);
        }

        var newRoleNames =
            await _userManager.GetRolesAsync(user);

        // =========================================================
        // Rule D: remove the target user's direct rows inherited
        // through the FINAL role set (requested roles). Covers
        // legacy overlaps too, since the whole set is re-linked.
        // =========================================================

        var overlappingAssignments =
            await FindOverlappingDirectAssignmentsAsync(
                dto.UserId,
                roles.Select(x => x.Id).ToList(),
                cancellationToken);

        if (overlappingAssignments.Count > 0)
        {
            _context.UserPermissionAssignments
                .RemoveRange(overlappingAssignments);
        }

        await _auditService.LogAsync(
            AuditActions.ReplaceRole,
            nameof(ApplicationUser),
            user.Id,
            new
            {
                Roles = oldRoleNames
            },
            new
            {
                Roles = newRoleNames
            },
            cancellationToken);

        await LogAutoRemovalsAsync(
            dto.UserId,
            overlappingAssignments,
            cancellationToken);

        // =========================================================
        // Cache invalidation runs after a successful commit
        // (afterCommit below), never inside the transaction.
        // =========================================================

        return Result.Succeeded(
            "User roles updated successfully.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager
                    .ClearUserPermissionsCacheAsync(dto.UserId));
    }

    //================ REMOVE =================

    public async Task<Result> RemoveRolesAsync(
        string userId,
        AssignUserRolesDto dto,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteInTransaction(
            async () =>
            {
        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure("User not found.");

        var roleIds = dto.RoleIds
            .Distinct()
            .ToList();

        if (roleIds.Count == 0)
            return Result.Failure("At least one role is required.");

        var roles = await _roleManager.Roles
            .Where(x => roleIds.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (roles.Count != roleIds.Count)
            return Result.Failure(
                "One or more roles are invalid.");

        var oldRoleNames =
            await _userManager.GetRolesAsync(user);

        var currentRoleNames =
            oldRoleNames.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

        var rolesToRemove = roles
            .Where(x =>
                currentRoleNames.Contains(x.Name!))
            .Select(x => x.Name!)
            .ToList();

        if (rolesToRemove.Count == 0)
            return Result.Succeeded(
                "User does not have the specified roles.");

        // The SuperAdminPromoter role is revoked only by the portal.
        if (rolesToRemove.Any(x =>
                string.Equals(
                    x,
                    SuperAdminKeys.PromoterRole,
                    StringComparison.OrdinalIgnoreCase)))
            return Result.Failure(
                "The SuperAdminPromoter role is managed by the SuperAdmin portal and cannot be removed here.");

        // The protected SuperAdmin role is revoked only by the portal,
        // for EVERY actor: the SuperAdmin ownership bypass below must
        // never bypass a protected-role restriction.
        if (rolesToRemove.Contains(
                SuperAdminKeys.Role,
                StringComparer.OrdinalIgnoreCase))
            return Result.Failure(
                "The SuperAdmin role is managed by the SuperAdmin portal and cannot be removed here.");

        // =========================================================
        // E1 assignment authorization (service level, mirrors
        // AssignRolesAsync): the protected-role guards above run
        // first and are never short-circuited by the SuperAdmin
        // bypass below.
        //  - EVERY actor (SuperAdmin included) must hold the
        //    operation permission RolePermission.UserRole.Delete.
        //  - A SuperAdmin (shared resolver) bypasses ONLY the
        //    exact-role ownership requirement for ordinary roles.
        //  - Ordinary actors must BOTH (1) hold the operation
        //    permission and (2) personally hold every removed role.
        // =========================================================

        var actorId = _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(actorId))
            return Result.Failure(
                "Unable to resolve the current user.");

        var actorPermissions =
            await _authorizationManager.GetPermissionsByUserAsync(
                actorId);

        if (!actorPermissions.Contains(
                RolePermissionPermissions.UserRole.Delete,
                StringComparer.OrdinalIgnoreCase))
            return Result.Failure(
                "You do not have permission to remove roles.");

        var isSuperAdmin =
            await _superAdminResolver.IsSuperAdminAsync(
                actorId,
                cancellationToken);

        if (!isSuperAdmin)
        {
            var ownedRoleNames = await GetUserRoleNamesAsync(
                actorId,
                cancellationToken);

            var ownedRoleNamesSet = ownedRoleNames.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

            var notOwnedRoleNames = rolesToRemove
                .Where(x => !ownedRoleNamesSet.Contains(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (notOwnedRoleNames.Count > 0)
                return Result.Failure(
                    "You can only remove roles you personally hold: " +
                    string.Join(", ", notOwnedRoleNames) + ".");
        }

        if (rolesToRemove.Contains(
            SystemRoles.SuperAdmin,
            StringComparer.OrdinalIgnoreCase))
        {
            var superAdminCount =
                await _userManager.GetUsersInRoleAsync(
                    SystemRoles.SuperAdmin);

            if (superAdminCount.Count <= 1)
                return Result.Failure(
                    "Cannot remove the SuperAdmin role from the last SuperAdmin user.");
        }

        var result =
            await _userManager.RemoveFromRolesAsync(
                user,
                rolesToRemove);

        if (!result.Succeeded)
            return HandleIdentityResult(result);

        var newRoleNames =
            await _userManager.GetRolesAsync(user);

        await _auditService.LogAsync(
            AuditActions.DeleteUserRole,
            nameof(ApplicationUser),
            user.Id,
            new
            {
                Roles = oldRoleNames
            },
            new
            {
                Roles = newRoleNames
            },
            cancellationToken);

        // =========================================================
        // Cache invalidation runs after a successful commit
        // (afterCommit below), never inside the transaction.
        // =========================================================

        return Result.Succeeded(
            "Roles removed successfully.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager
                    .ClearUserPermissionsCacheAsync(userId));
    }


    //================ HELPERS =================

    // Runs the mutation inside one transaction that also holds the
    // shared authorization lock (AuthorizationMutationLock), so role
    // assignment is mutually exclusive with direct group assignment
    // and role-group linking across service boundaries and instances.
    // This also makes ReplaceRolesAsync atomic (its RemoveFromRoles /
    // AddToRoles phases previously autocommitted separately).
    // Cache invalidation runs only after a successful commit and never
    // fails the committed operation. Transient lock timeouts/deadlocks
    // are retried with a bounded budget; the change tracker is cleared
    // between attempts so a rolled-back attempt leaves no pending
    // state.
    private async Task<Result> ExecuteInTransaction(
        Func<Task<Result>> action,
        CancellationToken cancellationToken,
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

    // Rule B/D reconciliation: a user holding roles must not keep
    // direct UserPermissionAssignment rows for groups those roles
    // already link - the role link alone grants them. Overlapping rows
    // are permanently removed (Option A) and recorded as one batched
    // AutoRemovePermissionGroup audit entry. R3: portal-managed
    // SuperAdmin group keys are excluded and never removed (the
    // seeded SuperAdmin role links them).
    private async Task<List<UserPermissionAssignment>>
        FindOverlappingDirectAssignmentsAsync(
            string userId,
            IReadOnlyCollection<string> roleIds,
            CancellationToken cancellationToken)
    {
        if (roleIds.Count == 0)
            return [];

        var linkedGroups = await _context.RolePermissionGroups
            .Where(x => roleIds.Contains(x.RoleId))
            .Select(x => new
            {
                x.PermissionGroupId,
                x.PermissionGroup.Key
            })
            .ToListAsync(cancellationToken);

        var groupIds = linkedGroups
            .Where(x => !SuperAdminKeys.IsProtectedGroupKey(x.Key))
            .Select(x => x.PermissionGroupId)
            .Distinct()
            .ToList();

        if (groupIds.Count == 0)
            return [];

        return await _context.UserPermissionAssignments
            .Where(x =>
                x.UserId == userId &&
                groupIds.Contains(x.PermissionGroupId))
            .ToListAsync(cancellationToken);
    }

    private async Task LogAutoRemovalsAsync(
        string userId,
        IReadOnlyCollection<UserPermissionAssignment>
            removedAssignments,
        CancellationToken cancellationToken)
    {
        if (removedAssignments.Count == 0)
            return;

        await _auditService.LogAsync(
            AuditActions.AutoRemovePermissionGroup,
            nameof(UserPermissionAssignment),
            userId,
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

    private async Task<List<string>> GetUserRoleNamesAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        return await _context.UserRoles
            .Where(x => x.UserId == userId)
            .Join(
                _roleManager.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => role.Name!)
            .ToListAsync(cancellationToken);
    }

    private static Result HandleIdentityResult(IdentityResult result)
    {
        if (result.Succeeded)
            return Result.Succeeded();


        return Result.Failure(
            string.Join(
                Environment.NewLine,
                result.Errors.Select(x => x.Description)));
    }
}