using Micro_ERP.Controllers.Auth;
using MicroERP.Application.Authorization.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// P6.1 endpoint protection facts for the two ordinary assignment
// controllers. Neither controller declares class-level authorization, so
// the effective policy of every action is exactly its own
// [Authorize(Policy = ...)] attribute. Every GET/POST/PUT/DELETE action
// must declare exactly one permission policy (never a Roles attribute).
// Reflection only - no HTTP pipeline (Mvc.Testing is not referenced in
// this solution).
public sealed class UserRoleAndUserPermissionControllerAuthorizationTests
{
    // ---------------------------------------------------------------
    // Shared helpers.
    // ---------------------------------------------------------------

    private static MethodInfo Action(Type controller, string name)
    {
        var method = controller.GetMethod(name);

        Assert.NotNull(method);

        return method!;
    }

    private static AuthorizeAttribute[] MethodAuthorize(
        Type controller,
        string name) =>
        Action(controller, name)
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .ToArray();

    private static string[] DeclaredActionNames(Type controller) =>
        controller
            .GetMethods(BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .OrderBy(x => x)
            .ToArray();

    private static void AssertNoClassLevelAuthorize(Type controller)
    {
        Assert.Empty(
            controller.GetCustomAttributes<AuthorizeAttribute>(true));
    }

    private static void AssertSingleActionPolicy(
        Type controller,
        string action,
        string expectedPolicy)
    {
        var authorize = MethodAuthorize(controller, action);

        var policy = Assert.Single(authorize);

        Assert.Equal(expectedPolicy, policy.Policy);
        Assert.True(
            string.IsNullOrEmpty(policy.Roles),
            $"Unexpected Roles '{policy.Roles}' on {action}.");
    }

    // ===============================================================
    // UserRolesController  (api/UserRoles)
    // ===============================================================

    private static readonly Type RolesController =
        typeof(UserRolesController);

    [Fact]
    public void UserRolesController_HasNoClassLevelAuthorize()
    {
        // Effective policy per action = its own action-level attribute.
        AssertNoClassLevelAuthorize(RolesController);

        var route = RolesController.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal("api/[controller]", route!.Template);
    }

    [Fact]
    public void UserRolesController_ExposesExactlyTheFiveActions()
    {
        Assert.Equal(
            new[]
            {
                "Assign",
                "GetRoles",
                "GetUserRoles",
                "Remove",
                "ReplaceRoles",
            },
            DeclaredActionNames(RolesController));
    }

    [Fact]
    public void GetUserRoles_GetUserRoles_RequiresUserRoleView()
    {
        var get = Action(RolesController, "GetUserRoles")
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("user/{userId}", get!.Template);

        AssertSingleActionPolicy(
            RolesController,
            nameof(UserRolesController.GetUserRoles),
            RolePermissionPermissions.UserRole.View);
        Assert.Equal(
            "RolePermission.UserRole.View",
            RolePermissionPermissions.UserRole.View);
    }

    [Fact]
    public void GetRoles_GetRoles_RequiresUserRoleView()
    {
        var get = Action(RolesController, "GetRoles")
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("roles", get!.Template);

        AssertSingleActionPolicy(
            RolesController,
            nameof(UserRolesController.GetRoles),
            RolePermissionPermissions.UserRole.View);
    }

    [Fact]
    public void Assign_PostAssign_RequiresUserRoleAssignUsers()
    {
        var post = Action(RolesController, "Assign")
            .GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Equal("{userId}/assign", post!.Template);

        AssertSingleActionPolicy(
            RolesController,
            nameof(UserRolesController.Assign),
            RolePermissionPermissions.UserRole.AssignUsers);
        Assert.Equal(
            "RolePermission.UserRole.AssignUsers",
            RolePermissionPermissions.UserRole.AssignUsers);
    }

    [Fact]
    public void ReplaceRoles_PutReplace_RequiresUserRoleReplace()
    {
        var put = Action(RolesController, "ReplaceRoles")
            .GetCustomAttribute<HttpPutAttribute>();

        Assert.NotNull(put);
        Assert.Equal("replace", put!.Template);

        AssertSingleActionPolicy(
            RolesController,
            nameof(UserRolesController.ReplaceRoles),
            RolePermissionPermissions.UserRole.Replace);
        Assert.Equal(
            "RolePermission.UserRole.ReplaceRole",
            RolePermissionPermissions.UserRole.Replace);
    }

    [Fact]
    public void Remove_PostRemove_RequiresUserRoleDelete()
    {
        var post = Action(RolesController, "Remove")
            .GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Equal("{userId}/remove", post!.Template);

        AssertSingleActionPolicy(
            RolesController,
            nameof(UserRolesController.Remove),
            RolePermissionPermissions.UserRole.Delete);
        Assert.Equal(
            "RolePermission.UserRole.Delete",
            RolePermissionPermissions.UserRole.Delete);
    }

    [Fact]
    public void UserRolesController_EveryActionDeclaresExactlyOnePolicyAndNoRoles()
    {
        AssertNoClassLevelAuthorize(RolesController);

        foreach (var name in DeclaredActionNames(RolesController))
        {
            var authorize = MethodAuthorize(RolesController, name);

            var policy = Assert.Single(authorize);

            Assert.False(string.IsNullOrEmpty(policy.Policy));
            Assert.True(
                string.IsNullOrEmpty(policy.Roles),
                $"Unexpected Roles '{policy.Roles}' on {name}.");
        }
    }

    // ===============================================================
    // UserPermissionController  (api/UserPermission)
    // ===============================================================

    private static readonly Type PermissionController =
        typeof(UserPermissionController);

    [Fact]
    public void UserPermissionController_HasNoClassLevelAuthorize()
    {
        // Effective policy per action = its own action-level attribute.
        AssertNoClassLevelAuthorize(PermissionController);

        var route =
            PermissionController.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal("api/[controller]", route!.Template);
    }

    [Fact]
    public void UserPermissionController_ExposesExactlyTheSevenActions()
    {
        Assert.Equal(
            new[]
            {
                "Add",
                "Get",
                "GetEffectivePermissionGroups",
                "GetEffectivePermissions",
                "RemoveAllOptionalPermissionGroups",
                "RemovePermissionGroup",
                "Replace",
            },
            DeclaredActionNames(PermissionController));
    }

    [Fact]
    public void Get_GetUserId_RequiresUserPermissionGroupView()
    {
        var get = Action(PermissionController, "Get")
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("{userId}", get!.Template);

        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.Get),
            RolePermissionPermissions.UserPermissionGroup.View);
        Assert.Equal(
            "RolePermission.UserPermissionGroup.View",
            RolePermissionPermissions.UserPermissionGroup.View);
    }

    [Fact]
    public void GetEffectivePermissions_GetUserIdEffective_RequiresIdentityUserView()
    {
        var get = Action(PermissionController, "GetEffectivePermissions")
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("{userId}/effective", get!.Template);

        // Deliberate: the effective-permissions read is governed by the
        // identity family key, NOT by the user-assignment view key.
        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.GetEffectivePermissions),
            IdentityPermissions.User.View);
        Assert.Equal("Identity.User.View", IdentityPermissions.User.View);
        Assert.NotEqual(
            RolePermissionPermissions.UserPermissionGroup.View,
            IdentityPermissions.User.View);
    }

    [Fact]
    public void GetEffectivePermissionGroups_GroupsEffective_RequiresIdentityUserView()
    {
        var get = Action(
                PermissionController,
                "GetEffectivePermissionGroups")
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(get);
        Assert.Equal("{userId}/groups/effective", get!.Template);

        // Deliberate: the effective-groups read is governed by the same
        // identity family key as the effective-permissions read above,
        // NOT by the user-assignment view key.
        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.GetEffectivePermissionGroups),
            IdentityPermissions.User.View);
        Assert.Equal("Identity.User.View", IdentityPermissions.User.View);
        Assert.NotEqual(
            RolePermissionPermissions.UserPermissionGroup.View,
            IdentityPermissions.User.View);
    }

    [Fact]
    public void Replace_Put_RequiresUserPermissionGroupReplace()
    {
        var put = Action(PermissionController, "Replace")
            .GetCustomAttribute<HttpPutAttribute>();

        Assert.NotNull(put);
        Assert.Null(put!.Template);

        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.Replace),
            RolePermissionPermissions.UserPermissionGroup.Replace);
        Assert.Equal(
            "RolePermission.UserPermissionGroup.ReplacePermissionsGroup",
            RolePermissionPermissions.UserPermissionGroup.Replace);
    }

    [Fact]
    public void Add_Post_RequiresUserPermissionGroupAssignUsers()
    {
        var post = Action(PermissionController, "Add")
            .GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(post);
        Assert.Null(post!.Template);

        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.Add),
            RolePermissionPermissions.UserPermissionGroup.AssignUsers);
        Assert.Equal(
            "RolePermission.UserPermissionGroup.AssignUsers",
            RolePermissionPermissions.UserPermissionGroup.AssignUsers);
    }

    [Fact]
    public void RemovePermissionGroup_DeleteGroupsKey_RequiresUserPermissionGroupDelete()
    {
        var delete = Action(PermissionController, "RemovePermissionGroup")
            .GetCustomAttribute<HttpDeleteAttribute>();

        Assert.NotNull(delete);
        Assert.Equal("{userId}/groups/{key}", delete!.Template);

        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.RemovePermissionGroup),
            RolePermissionPermissions.UserPermissionGroup.Delete);
    }

    [Fact]
    public void RemoveAllOptionalPermissionGroups_DeleteGroups_RequiresUserPermissionGroupDelete()
    {
        var delete = Action(
                PermissionController,
                "RemoveAllOptionalPermissionGroups")
            .GetCustomAttribute<HttpDeleteAttribute>();

        Assert.NotNull(delete);
        Assert.Equal("{userId}/groups", delete!.Template);

        AssertSingleActionPolicy(
            PermissionController,
            nameof(UserPermissionController.RemoveAllOptionalPermissionGroups),
            RolePermissionPermissions.UserPermissionGroup.Delete);
        Assert.Equal(
            "RolePermission.UserPermissionGroup.Delete",
            RolePermissionPermissions.UserPermissionGroup.Delete);
    }

    [Fact]
    public void UserPermissionController_EveryActionDeclaresExactlyOnePolicyAndNoRoles()
    {
        AssertNoClassLevelAuthorize(PermissionController);

        foreach (var name in DeclaredActionNames(PermissionController))
        {
            var authorize = MethodAuthorize(PermissionController, name);

            var policy = Assert.Single(authorize);

            Assert.False(string.IsNullOrEmpty(policy.Policy));
            Assert.True(
                string.IsNullOrEmpty(policy.Roles),
                $"Unexpected Roles '{policy.Roles}' on {name}.");
        }
    }
}
