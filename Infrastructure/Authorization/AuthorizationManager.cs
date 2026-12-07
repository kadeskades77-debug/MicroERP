using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MicroERP.Infrastructure.Authorization
{
    public class AuthorizationManager : IAuthorizationManager
    {
        private readonly IApplicationDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly UserManager<ApplicationUser> _userManager;

        public AuthorizationManager(
            IApplicationDbContext context,
            IMemoryCache cache,
            UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _cache = cache;
            _userManager = userManager;
        }

        // ================= USER PERMISSIONS =================
        public async Task<IReadOnlyList<string>> GetPermissionsByUserAsync(string userId)
        {
            var cacheKey = GetUserCacheKey(userId);

            if (_cache.TryGetValue(
                cacheKey,
                out List<string>? cachedPermissions))
            {
                return cachedPermissions!;
            }

            var directPermissions =
                _context.UserPermissionAssignments
                    .Where(x => x.UserId == userId)
                    .SelectMany(x =>
                        x.PermissionGroup.PermissionGroupPermissions)
                    .Select(x => x.Permission.Key);

            var rolePermissions =
                _context.UserRoles
                    .Where(x => x.UserId == userId)
                    .Join(
                        _context.RolePermissionGroups,
                        userRole => userRole.RoleId,
                        roleGroup => roleGroup.RoleId,
                        (userRole, roleGroup) => roleGroup)
                    .SelectMany(x =>
                        x.PermissionGroup.PermissionGroupPermissions)
                    .Select(x => x.Permission.Key);

            var permissions =
                await directPermissions
                    .Concat(rolePermissions)
                    .Distinct()
                    .ToListAsync();

            _cache.Set(
                cacheKey,
                permissions,
                TimeSpan.FromMinutes(30));

            return permissions;
        }


        // ================= EFFECTIVE PERMISSIONS DETAILS =================

        public async Task<Result<List<EffectivePermissionDto>>> GetEffectivePermissionsDetailsAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            var permissionKeys =
                await GetPermissionsByUserAsync(userId);

            if (permissionKeys.Count == 0)
                return Result<List<EffectivePermissionDto>>
                    .Succeeded([]);

            var effectivePermissions = await _context.Permissions
                .AsNoTracking()
                .Where(x => permissionKeys.Contains(x.Key))
                .Select(x => new EffectivePermissionDto
                {
                    Key = x.Key,
                    Name = x.Name,
                    Description = x.Description
                })
                .ToListAsync(cancellationToken);

            return Result<List<EffectivePermissionDto>>
                .Succeeded(effectivePermissions);
        }


        // ================= EFFECTIVE PERMISSION GROUPS =================

        public async Task<Result<List<EffectivePermissionGroupDto>>> GetEffectivePermissionGroupsAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId) ||
                !await _userManager.Users.AnyAsync(
                    x => x.Id == userId,
                    cancellationToken))
            {
                return Result<List<EffectivePermissionGroupDto>>
                    .Failure("User not found.");
            }

            var directGroups = await _context
                .UserPermissionAssignments
                .Where(x => x.UserId == userId)
                .Select(x => new
                {
                    x.PermissionGroupId,
                    x.PermissionGroup.Key,
                    x.PermissionGroup.Name
                })
                .ToListAsync(cancellationToken);

            var roleDerivedGroups = await (
                from userRole in _context.UserRoles
                    .Where(x => x.UserId == userId)
                join roleGroup in _context.RolePermissionGroups
                    on userRole.RoleId equals roleGroup.RoleId
                select new
                {
                    roleGroup.PermissionGroupId,
                    roleGroup.PermissionGroup.Key,
                    roleGroup.PermissionGroup.Name
                })
                .Distinct()
                .ToListAsync(cancellationToken);

            var merged =
                new Dictionary<int, (string Key, string Name, bool Direct, bool RoleDerived)>();

            foreach (var group in directGroups)
            {
                merged[group.PermissionGroupId] =
                    (group.Key, group.Name, true, false);
            }

            foreach (var group in roleDerivedGroups)
            {
                if (merged.TryGetValue(
                        group.PermissionGroupId,
                        out var existing))
                {
                    merged[group.PermissionGroupId] =
                        (existing.Key, existing.Name, true, true);
                }
                else
                {
                    merged[group.PermissionGroupId] =
                        (group.Key, group.Name, false, true);
                }
            }

            var effectiveGroups = merged
                .Select(x => new EffectivePermissionGroupDto
                {
                    PermissionGroupId = x.Key,
                    Key = x.Value.Key,
                    Name = x.Value.Name,
                    Source = x.Value.Direct && x.Value.RoleDerived
                        ? EffectivePermissionGroupSource.Both
                        : x.Value.Direct
                            ? EffectivePermissionGroupSource.Direct
                            : EffectivePermissionGroupSource.RoleDerived,
                })
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Result<List<EffectivePermissionGroupDto>>
                .Succeeded(effectiveGroups);
        }


        // ================= CACHE INVALIDATION =================
        public Task ClearUserPermissionsCacheAsync(string userId)
        {
            _cache.Remove(
                GetUserCacheKey(userId));

            return Task.CompletedTask;
        }

        public async Task ClearUsersPermissionsCacheAsync(IEnumerable<string> userIds)
        {
            foreach (var userId in userIds.Distinct())
            {
                _cache.Remove(
                    GetUserCacheKey(userId));
            }

            await Task.CompletedTask;
        }

        public async Task ClearRoleUsersPermissionsCacheAsync(string roleId,
        CancellationToken cancellationToken = default)
        {
            var userIds = await _context.UserRoles
                .Where(x => x.RoleId == roleId)
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);

            await ClearUsersPermissionsCacheAsync(userIds);
        }

        // ================= HELPER  =======================
        private static string GetUserCacheKey(string userId)
        {
            return $"permissions:user:{userId}";
        }

    }
}
