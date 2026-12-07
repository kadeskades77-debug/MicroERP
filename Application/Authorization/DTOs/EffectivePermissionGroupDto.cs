namespace MicroERP.Application.Authorization.DTOs;

// Where an effective permission group comes from for a given user:
// a direct UserPermissionAssignment row, a Role-derived
// (UserRoles -> RolePermissionGroups) link, or both.
public enum EffectivePermissionGroupSource
{
    Direct,
    RoleDerived,
    Both,
}

// One effective permission group for a user, deduplicated by
// PermissionGroupId. Additive contract: the existing direct-only
// GET /api/UserPermission/{userId} endpoint and its ownership
// semantics are unchanged.
public class EffectivePermissionGroupDto
{
    public int PermissionGroupId { get; set; }

    public string Key { get; set; } = null!;

    public string Name { get; set; } = null!;

    public EffectivePermissionGroupSource Source { get; set; }
}
