using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.DTOs;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace MicroERP.Infrastructure.Services;

public class SuperAdminPromotionService
    : ISuperAdminPromotionService
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuditService _auditService;
    private readonly IAuthorizationManager _authorizationManager;

    public SuperAdminPromotionService(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        UserManager<ApplicationUser> userManager,
        IAuditService auditService,
        IAuthorizationManager authorizationManager)
    {
        _context = context;
        _currentUserService = currentUserService;
        _userManager = userManager;
        _auditService = auditService;
        _authorizationManager = authorizationManager;
    }

    //================ GET USERS =================

    public async Task<Result<List<SuperAdminPromotionUserDto>>> GetUsersAsync(
        CancellationToken cancellationToken = default)
    {
        var users =
            await _context.Users
                .AsNoTracking()
                .OrderBy(x => x.FullName)
                .ThenBy(x => x.Email)
                .Select(x => new
                {
                    x.Id,
                    x.FullName,
                    x.Email,
                    x.IsActive
                })
                .ToListAsync(cancellationToken);

        var superAdminUserIds =
            await GetUserIdsInRoleAsync(
                SuperAdminKeys.Role,
                cancellationToken);

        var promoterUserIds =
            await GetUserIdsInRoleAsync(
                SuperAdminKeys.PromoterRole,
                cancellationToken);

        var managerUserIds =
            await GetPromotionManagerUserIdsAsync(
                cancellationToken);

        var result = users
            .Select(x => new SuperAdminPromotionUserDto
            {
                Id = x.Id,
                FullName = x.FullName,
                Email = x.Email,
                IsActive = x.IsActive,
                IsSuperAdmin = superAdminUserIds.Contains(x.Id),
                IsPromoter = promoterUserIds.Contains(x.Id),
                IsPromotionManager = managerUserIds.Contains(x.Id)
            })
            .ToList();

        return Result<List<SuperAdminPromotionUserDto>>
            .Succeeded(result);
    }

    //================ PROMOTE TO SUPER ADMIN =================

    public async Task<Result> PromoteToSuperAdminAsync(
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        var currentUserId =
            _currentUserService.UserId;

        if (string.IsNullOrWhiteSpace(currentUserId))
            return Result.Failure(
                "User not authenticated.");

        if (string.IsNullOrWhiteSpace(targetUserId))
            return Result.Failure(
                "Target user is required.");

        // =========================================================
        // N1: a Promote holder must not promote themselves.
        // =========================================================

        if (string.Equals(
                currentUserId,
                targetUserId,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                "You cannot promote yourself to the SuperAdmin role.");
        }

        // =========================================================
        // Validate Target
        // =========================================================

        var target =
            await _userManager.FindByIdAsync(targetUserId);

        if (target is null)
            return Result.Failure(
                "User not found.");

        if (!target.IsActive)
            return Result.Failure(
                "Inactive users cannot be promoted to SuperAdmin.");

        var oldRoleNames =
            await _userManager.GetRolesAsync(target);

        if (oldRoleNames.Any(x =>
                string.Equals(
                    x,
                    SuperAdminKeys.Role,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure(
                "User already has the SuperAdmin role.");
        }

        // =========================================================
        // Transaction: role assignment + audit, committed atomically.
        // =========================================================

        return await ExecuteInTransactionAsync(
            async () =>
            {
                var addResult =
                    await _userManager.AddToRolesAsync(
                        target,
                        [SuperAdminKeys.Role]);

                if (!addResult.Succeeded)
                    return HandleIdentityResult(addResult);

                await _auditService.LogAsync(
                    AuditActions.Promote,
                    nameof(ApplicationUser),
                    target.Id,
                    new
                    {
                        Roles = oldRoleNames
                    },
                    new
                    {
                        Roles = oldRoleNames
                            .Append(SuperAdminKeys.Role)
                            .ToList()
                    },
                    cancellationToken);

                return Result.Succeeded(
                    "User promoted to SuperAdmin.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager.ClearUserPermissionsCacheAsync(
                    targetUserId));
    }

    //================ GRANT / REVOKE PROMOTER =================

    public async Task<Result> GrantPromoterAsync(
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetUserId))
            return Result.Failure(
                "Target user is required.");

        var target =
            await _userManager.FindByIdAsync(targetUserId);

        if (target is null)
            return Result.Failure(
                "User not found.");

        var oldRoleNames =
            await _userManager.GetRolesAsync(target);

        if (oldRoleNames.Any(x =>
                string.Equals(
                    x,
                    SuperAdminKeys.PromoterRole,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure(
                "User is already a SuperAdmin promoter.");
        }

        // A4: self-grant is allowed (and audited like any other grant).
        return await ExecuteInTransactionAsync(
            async () =>
            {
                var addResult =
                    await _userManager.AddToRolesAsync(
                        target,
                        [SuperAdminKeys.PromoterRole]);

                if (!addResult.Succeeded)
                    return HandleIdentityResult(addResult);

                await _auditService.LogAsync(
                    AuditActions.AssignRole,
                    nameof(ApplicationUser),
                    target.Id,
                    new
                    {
                        Roles = oldRoleNames
                    },
                    new
                    {
                        Roles = oldRoleNames
                            .Append(SuperAdminKeys.PromoterRole)
                            .ToList()
                    },
                    cancellationToken);

                return Result.Succeeded(
                    "SuperAdmin promoter granted.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager.ClearUserPermissionsCacheAsync(
                    targetUserId));
    }

    public async Task<Result> RevokePromoterAsync(
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetUserId))
            return Result.Failure(
                "Target user is required.");

        var target =
            await _userManager.FindByIdAsync(targetUserId);

        if (target is null)
            return Result.Failure(
                "User not found.");

        var oldRoleNames =
            await _userManager.GetRolesAsync(target);

        if (!oldRoleNames.Any(x =>
                string.Equals(
                    x,
                    SuperAdminKeys.PromoterRole,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure(
                "User is not a SuperAdmin promoter.");
        }

        return await ExecuteInTransactionAsync(
            async () =>
            {
                var removeResult =
                    await _userManager.RemoveFromRolesAsync(
                        target,
                        [SuperAdminKeys.PromoterRole]);

                if (!removeResult.Succeeded)
                    return HandleIdentityResult(removeResult);

                await _auditService.LogAsync(
                    AuditActions.DeleteUserRole,
                    nameof(ApplicationUser),
                    target.Id,
                    new
                    {
                        Roles = oldRoleNames
                    },
                    new
                    {
                        Roles = oldRoleNames
                            .Where(x =>
                                !string.Equals(
                                    x,
                                    SuperAdminKeys.PromoterRole,
                                    StringComparison.OrdinalIgnoreCase))
                            .ToList()
                    },
                    cancellationToken);

                return Result.Succeeded(
                    "SuperAdmin promoter revoked.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager.ClearUserPermissionsCacheAsync(
                    targetUserId));
    }

    //================ GRANT / REVOKE PROMOTION MANAGER =================

    public async Task<Result> GrantPromotionManagerAsync(
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetUserId))
            return Result.Failure(
                "Target user is required.");

        var userExists =
            await _context.Users
                .AnyAsync(
                    x => x.Id == targetUserId,
                    cancellationToken);

        if (!userExists)
            return Result.Failure(
                "User not found.");

        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x =>
                        x.Key ==
                        SuperAdminKeys.PromotionManagersGroup,
                    cancellationToken);

        if (group is null)
            return Result.Failure(
                "The SuperAdmin promotion managers group is not seeded.");

        var existsInDatabase =
            await _context.UserPermissionAssignments
                .AnyAsync(
                    x =>
                        x.UserId == targetUserId &&
                        x.PermissionGroupId == group.Id,
                    cancellationToken);

        if (existsInDatabase)
            return Result.Failure(
                "User is already a SuperAdmin promotion manager.");

        return await ExecuteInTransactionAsync(
            async () =>
            {
                var assignmentResult =
                    await EnsureDirectGroupAssignmentAsync(
                        targetUserId,
                        SuperAdminKeys.PromotionManagersGroup,
                        cancellationToken);

                if (!assignmentResult.Success)
                    return assignmentResult;

                await _auditService.LogAsync(
                    AuditActions.AssignPermissionGroup,
                    nameof(ApplicationUser),
                    targetUserId,
                    null,
                    new
                    {
                        PermissionGroups = new[]
                        {
                            SuperAdminKeys.PromotionManagersGroup
                        }
                    },
                    cancellationToken);

                return Result.Succeeded(
                    "SuperAdmin promotion manager granted.");
            },
            cancellationToken,
            afterCommit: () =>
                _authorizationManager.ClearUserPermissionsCacheAsync(
                    targetUserId));
    }

    public async Task<Result> RevokePromotionManagerAsync(
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetUserId))
            return Result.Failure(
                "Target user is required.");

        var userExists =
            await _context.Users
                .AnyAsync(
                    x => x.Id == targetUserId,
                    cancellationToken);

        if (!userExists)
            return Result.Failure(
                "User not found.");

        var assignment =
            await _context.UserPermissionAssignments
                .FirstOrDefaultAsync(
                    x =>
                        x.UserId == targetUserId &&
                        x.PermissionGroup.Key ==
                            SuperAdminKeys.PromotionManagersGroup,
                    cancellationToken);

        if (assignment is null)
            return Result.Failure(
                "User is not a SuperAdmin promotion manager.");

        // =========================================================
        // Last-holder guard, evaluated INSIDE the mutation
        // transaction (serializable) before any change is applied:
        // excluding the target, at least one effective
        // ManagePromoters holder must remain.
        // =========================================================

        return await ExecuteInTransactionAsync(
            async () =>
            {
                var remainingHolders =
                    await CountPromotionManagersAsync(
                        excludeUserId: targetUserId,
                        cancellationToken);

                if (remainingHolders == 0)
                {
                    return Result.Failure(
                        "Cannot revoke the last SuperAdmin promotion manager.");
                }

                _context.UserPermissionAssignments
                    .Remove(assignment);

                await _auditService.LogAsync(
                    AuditActions.Delete,
                    nameof(ApplicationUser),
                    targetUserId,
                    new
                    {
                        PermissionGroups = new[]
                        {
                            SuperAdminKeys.PromotionManagersGroup
                        }
                    },
                    null,
                    cancellationToken);

                return Result.Succeeded(
                    "SuperAdmin promotion manager revoked.");
            },
            cancellationToken,
            isolationLevel: IsolationLevel.Serializable,
            afterCommit: () =>
                _authorizationManager.ClearUserPermissionsCacheAsync(
                    targetUserId));
    }

    //================ HELPERS =================

    private async Task<List<string>> GetUserIdsInRoleAsync(
        string roleName,
        CancellationToken cancellationToken)
    {
        var normalizedName =
            roleName.ToUpperInvariant();

        return await _context.UserRoles
            .Join(
                _context.Roles
                    .Where(x =>
                        x.NormalizedName == normalizedName),
                userRole =>
                    userRole.RoleId,
                role =>
                    role.Id,
                (userRole, role) =>
                    userRole.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private async Task<HashSet<string>> GetPromotionManagerUserIdsAsync(
        CancellationToken cancellationToken)
    {
        var groupKey =
            SuperAdminKeys.PromotionManagersGroup;

        var directUserIds =
            await _context.UserPermissionAssignments
                .Where(x =>
                    x.PermissionGroup.Key == groupKey)
                .Select(x =>
                    x.UserId)
                .ToListAsync(cancellationToken);

        var roleUserIds =
            await _context.UserRoles
                .Join(
                    _context.RolePermissionGroups
                        .Where(x =>
                            x.PermissionGroup.Key == groupKey),
                    userRole =>
                        userRole.RoleId,
                    roleGroup =>
                        roleGroup.RoleId,
                    (userRole, roleGroup) =>
                        userRole.UserId)
                .ToListAsync(cancellationToken);

        return directUserIds
            .Concat(roleUserIds)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task<int> CountPromotionManagersAsync(
        string? excludeUserId,
        CancellationToken cancellationToken)
    {
        var holders =
            await GetPromotionManagerUserIdsAsync(
                cancellationToken);

        return holders.Count(x =>
            excludeUserId is null ||
            !string.Equals(
                x,
                excludeUserId,
                StringComparison.OrdinalIgnoreCase));
    }

    private async Task<Result> EnsureDirectGroupAssignmentAsync(
        string userId,
        string groupKey,
        CancellationToken cancellationToken)
    {
        var group =
            await _context.PermissionGroups
                .FirstOrDefaultAsync(
                    x => x.Key == groupKey,
                    cancellationToken);

        if (group is null)
            return Result.Failure(
                $"Permission group '{groupKey}' is not seeded.");

        var existsInDatabase =
            await _context.UserPermissionAssignments
                .AnyAsync(
                    x =>
                        x.UserId == userId &&
                        x.PermissionGroupId == group.Id,
                    cancellationToken);

        if (existsInDatabase)
            return Result.Succeeded();

        await _context.UserPermissionAssignments
            .AddAsync(
                new UserPermissionAssignment
                {
                    UserId = userId,
                    PermissionGroupId = group.Id
                },
                cancellationToken);

        return Result.Succeeded();
    }

    private static Result HandleIdentityResult(
        IdentityResult result)
    {
        if (result.Succeeded)
            return Result.Succeeded();

        return Result.Failure(
            string.Join(
                Environment.NewLine,
                result.Errors.Select(x =>
                    x.Description)));
    }

    private async Task<Result> ExecuteInTransactionAsync(
        Func<Task<Result>> action,
        CancellationToken cancellationToken,
        IsolationLevel isolationLevel =
            IsolationLevel.Unspecified,
        Func<Task>? afterCommit = null)
    {
        var strategy =
            _context.Database
                .CreateExecutionStrategy();

        return await strategy.ExecuteAsync(
            async () =>
            {
                // The IsolationLevel overload is relational-only; non-
                // relational providers (e.g. InMemory in tests) use the
                // plain overload. Serializable closes the count-then-
                // revoke race on SQL Server.
                var supportsIsolationLevel =
                    isolationLevel != IsolationLevel.Unspecified &&
                    string.Equals(
                        _context.Database.ProviderName,
                        "Microsoft.EntityFrameworkCore.SqlServer",
                        StringComparison.Ordinal);

                await using var transaction =
                    supportsIsolationLevel
                        ? await _context.Database
                            .BeginTransactionAsync(
                                isolationLevel,
                                cancellationToken)
                        : await _context.Database
                            .BeginTransactionAsync(
                                cancellationToken);

                try
                {
                    var result = await action();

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

                    if (afterCommit is not null)
                        await afterCommit();

                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    throw;
                }
            });
    }
}
