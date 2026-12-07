namespace MicroERP.Application.Authorization.Permissions;

public static class SuperAdminPermissions
{
    public const string Promote = "SuperAdmin.Promote";

    public const string ManagePromoters = "SuperAdmin.ManagePromoters";
}

// Shared keys for the protected SuperAdmin authorization model.
// Consumed by the ordinary assignment guards, the portal promotion
// service, and the definition provider so a single spelling is used
// everywhere.
public static class SuperAdminKeys
{
    // Generic SuperAdmin role / permission group (recognition model).
    public const string Role = "SuperAdmin";

    public const string Group = "SuperAdmin";

    // Dedicated promoter role and its dedicated permission group.
    public const string PromoterRole = "SuperAdminPromoter";

    public const string PromoterGroup = "SuperAdminPromoter";

    // Dedicated carrier group for SuperAdmin.ManagePromoters.
    public const string PromotionManagersGroup = "SuperAdminPromotionManagers";

    // Every permission whose key starts with this prefix is protected:
    // it may never be assigned through an ordinary API/screen, even by
    // a SuperAdmin, and is never linked into the generic SuperAdmin group.
    public const string ProtectedPermissionPrefix = "SuperAdmin.";

    // Groups whose membership is managed only by the SuperAdmin portal
    // (plus the seeder): never assignable through ordinary APIs.
    public static readonly string[] ProtectedGroupKeys =
    [
        Group,
        PromoterGroup,
        PromotionManagersGroup
    ];

    public static bool IsProtectedGroupKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        return ProtectedGroupKeys.Contains(
            key,
            StringComparer.OrdinalIgnoreCase);
    }

    public static bool IsProtectedPermissionKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        return key.StartsWith(
            ProtectedPermissionPrefix,
            StringComparison.OrdinalIgnoreCase);
    }

    // Roles whose assignment/revocation is portal-only.
    public static bool IsProtectedRoleName(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
            return false;

        return string.Equals(
                   roleName,
                   Role,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   roleName,
                   PromoterRole,
                   StringComparison.OrdinalIgnoreCase);
    }
}
