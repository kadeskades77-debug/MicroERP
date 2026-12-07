using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Common.Models;

namespace MicroERP.Application.Authorization.Interfaces;

public interface IAuthorizationManager
{
    Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
        string userId);

    Task<Result<List<EffectivePermissionDto>>> GetEffectivePermissionsDetailsAsync(
        string userId,
        CancellationToken cancellationToken = default);

    // Effective permission groups for a user: direct assignments union
    // role-derived links, deduplicated by PermissionGroupId, each marked
    // with its source. Default implementation keeps existing test stubs
    // source-compatible; AuthorizationManager provides the real query.
    Task<Result<List<EffectivePermissionGroupDto>>> GetEffectivePermissionGroupsAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Result<List<EffectivePermissionGroupDto>>.Succeeded([]));

    Task ClearUserPermissionsCacheAsync(
        string userId);

    Task ClearUsersPermissionsCacheAsync(
        IEnumerable<string> userIds);

    Task ClearRoleUsersPermissionsCacheAsync(
        string roleId,
        CancellationToken cancellationToken = default);
}