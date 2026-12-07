namespace MicroERP.Application.Authorization.Interfaces;

// Shared rules for recognizing SuperAdmin authority (binding decisions:
// Role-only SuperAdmin identity; portal eligibility additionally includes
// holders of SuperAdmin.Promote or SuperAdmin.ManagePromoters). Used by
// the portal policy handler and the ordinary assignment services so a
// single spelling of the rules exists.
public interface ISuperAdminResolver
{
    // Recognition: SuperAdmin Role only. Direct membership in the legacy
    // "SuperAdmin" permission group is NOT identity and grants no
    // SuperAdmin recognition.
    Task<bool> IsSuperAdminAsync(
        string userId,
        CancellationToken cancellationToken = default);

    // Portal eligibility (A2): IsSuperAdminAsync OR holder of
    // SuperAdmin.Promote OR holder of SuperAdmin.ManagePromoters.
    Task<bool> HasPortalAccessAsync(
        string userId,
        CancellationToken cancellationToken = default);

    // Exact permission key held through a direct group assignment or a
    // role-inherited group link.
    Task<bool> HasPermissionAsync(
        string userId,
        string permissionKey,
        CancellationToken cancellationToken = default);
}
