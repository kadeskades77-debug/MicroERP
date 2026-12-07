using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;

namespace MicroERP.Application.Authorization.Providers;

// Defines the two protected SuperAdmin capability permissions and their
// dedicated carrier groups. The generic SuperAdmin group is intentionally
// NOT a group here: PermissionSeeder owns it and must never receive
// SuperAdmin.* permissions (see PermissionSeeder.LinkSuperAdminPermissionsAsync
// and CleanupProtectedSuperAdminGroupLinksAsync).
public class SuperAdminDefinitionProvider
    : IMultiPermissionDefinitionProvider
{
    public IEnumerable<PermissionGroupDefinition> Groups =>
    [
        new(
            key: SuperAdminKeys.PromoterGroup,
            name: "SuperAdmin Promoters",
            description:
                "Holders may promote users to SuperAdmin through the SuperAdmin portal.",
            isSystem: true),

        new(
            key: SuperAdminKeys.PromotionManagersGroup,
            name: "SuperAdmin Promotion Managers",
            description:
                "Holders may grant and revoke SuperAdmin promotion authority through the SuperAdmin portal.",
            isSystem: true)
    ];

    public IEnumerable<PermissionDefinition> GetPermissions()
    {
        yield return new(
            SuperAdminKeys.PromoterGroup,
            SuperAdminPermissions.Promote,
            "Promote Users to SuperAdmin",
            "Allows promoting users to the SuperAdmin role through the SuperAdmin portal.");

        yield return new(
            SuperAdminKeys.PromotionManagersGroup,
            SuperAdminPermissions.ManagePromoters,
            "Manage SuperAdmin Promoters",
            "Allows granting and revoking SuperAdmin.Promote authority through the SuperAdmin portal.");
    }
}
