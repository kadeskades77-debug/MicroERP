using System.Reflection;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Providers;
using Micro_ERP.Controllers.Attendance;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace MicroERP.OvertimePolicyTests;

public sealed class OvertimePolicyPermissionTests
{
    [Fact]
    public void PermissionConstants_MatchExpectedKeys()
    {
        Assert.Equal("HR.OvertimePolicy.View", HRPermissions.OvertimePolicy.View);
        Assert.Equal("HR.OvertimePolicy.Create", HRPermissions.OvertimePolicy.Create);
        Assert.Equal("HR.OvertimePolicy.Update", HRPermissions.OvertimePolicy.Update);
        Assert.Equal("HR.OvertimePolicy.Delete", HRPermissions.OvertimePolicy.Delete);
    }

    [Fact]
    public void HRDefinitionProvider_YieldsFourPermissions_UnderOvertimePolicyGroup()
    {
        var provider = new HRDefinitionProvider();

        var group = Assert.Single(
            provider.Groups,
            g => g.Key == "OvertimePolicy");

        Assert.Equal("Overtime Policies", group.Name);

        var permissions = provider.GetPermissions().ToList();

        var overtimePolicyPermissions = permissions
            .Where(p => p.GroupKey == "OvertimePolicy")
            .ToList();

        Assert.Equal(4, overtimePolicyPermissions.Count);

        var view = Assert.Single(
            overtimePolicyPermissions,
            p => p.Key == HRPermissions.OvertimePolicy.View);
        Assert.Equal("View Overtime Policies", view.Name);

        var create = Assert.Single(
            overtimePolicyPermissions,
            p => p.Key == HRPermissions.OvertimePolicy.Create);
        Assert.Equal("Create Overtime Policy", create.Name);

        var update = Assert.Single(
            overtimePolicyPermissions,
            p => p.Key == HRPermissions.OvertimePolicy.Update);
        Assert.Equal("Update Overtime Policy", update.Name);

        var delete = Assert.Single(
            overtimePolicyPermissions,
            p => p.Key == HRPermissions.OvertimePolicy.Delete);
        Assert.Equal("Delete Overtime Policy", delete.Name);
    }

    [Fact]
    public void Controller_HasClassLevelAuthorize_AndPerActionPolicies()
    {
        var classAuthorize = typeof(OvertimePolicyController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        var classLevel = Assert.Single(classAuthorize);
        Assert.True(string.IsNullOrEmpty(classLevel.Policy));

        Assert.Equal(
            HRPermissions.OvertimePolicy.View,
            GetPolicyAttribute("GetAll").Policy);

        Assert.Equal(
            HRPermissions.OvertimePolicy.View,
            GetPolicyAttribute("GetById").Policy);

        Assert.Equal(
            HRPermissions.OvertimePolicy.Create,
            GetPolicyAttribute("Create").Policy);

        Assert.Equal(
            HRPermissions.OvertimePolicy.Update,
            GetPolicyAttribute("Update").Policy);

        Assert.Equal(
            HRPermissions.OvertimePolicy.Delete,
            GetPolicyAttribute("Delete").Policy);
    }

    private static AuthorizeAttribute GetPolicyAttribute(string methodName)
    {
        var method = typeof(OvertimePolicyController).GetMethod(
            methodName,
            BindingFlags.Public |
            BindingFlags.Instance |
            BindingFlags.DeclaredOnly);

        Assert.NotNull(method);

        var attribute = method!
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)
            .Cast<AuthorizeAttribute>()
            .SingleOrDefault(x => !string.IsNullOrEmpty(x.Policy));

        Assert.NotNull(attribute);

        return attribute!;
    }
}
