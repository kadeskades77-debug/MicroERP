using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Infrastructure.Authorization;

// Pure EF implementation: no UserManager, no memory cache. Portal
// eligibility is evaluated against the current rows so revoking a
// capability takes effect immediately for the SuperAdmin portal policy.
public class SuperAdminResolver : ISuperAdminResolver
{
    private readonly IApplicationDbContext _context;

    public SuperAdminResolver(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<bool> IsSuperAdminAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return false;

        // =========================================================
        // SuperAdmin Role (sole identity source)
        // =========================================================

        return
            await _context.UserRoles
                .Where(x =>
                    x.UserId == userId)
                .Join(
                    _context.Roles,
                    userRole =>
                        userRole.RoleId,
                    role =>
                        role.Id,
                    (userRole, role) =>
                        role)
                .AnyAsync(
                    x =>
                        x.NormalizedName ==
                        SuperAdminKeys.Role.ToUpperInvariant(),
                    cancellationToken);
    }

    public async Task<bool> HasPortalAccessAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return false;

        if (await IsSuperAdminAsync(userId, cancellationToken))
            return true;

        return await HasPermissionAsync(
                   userId,
                   SuperAdminPermissions.Promote,
                   cancellationToken)
            || await HasPermissionAsync(
                   userId,
                   SuperAdminPermissions.ManagePromoters,
                   cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(
        string userId,
        string permissionKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(permissionKey))
        {
            return false;
        }

        // =========================================================
        // Direct Group Assignment
        // =========================================================

        var direct =
            await _context.UserPermissionAssignments
                .Where(x =>
                    x.UserId == userId)
                .SelectMany(x =>
                    x.PermissionGroup.PermissionGroupPermissions)
                .AnyAsync(
                    x =>
                        x.Permission.Key == permissionKey,
                    cancellationToken);

        if (direct)
            return true;

        // =========================================================
        // Role-Inherited Group Link
        // =========================================================

        var viaRole =
            await _context.UserRoles
                .Where(x =>
                    x.UserId == userId)
                .Join(
                    _context.RolePermissionGroups,
                    userRole =>
                        userRole.RoleId,
                    roleGroup =>
                        roleGroup.RoleId,
                    (userRole, roleGroup) =>
                        roleGroup)
                .SelectMany(x =>
                    x.PermissionGroup.PermissionGroupPermissions)
                .AnyAsync(
                    x =>
                        x.Permission.Key == permissionKey,
                    cancellationToken);

        return viaRole;
    }
}
