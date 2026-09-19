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

    Task ClearUserPermissionsCacheAsync(
        string userId);

    Task ClearUsersPermissionsCacheAsync(
        IEnumerable<string> userIds);

    Task ClearRoleUsersPermissionsCacheAsync(
        string roleId,
        CancellationToken cancellationToken = default);
}