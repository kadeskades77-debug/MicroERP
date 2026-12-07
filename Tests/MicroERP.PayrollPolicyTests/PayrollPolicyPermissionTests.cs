using System.Reflection;
using Micro_ERP.Controllers.Payroll;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Providers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

public sealed class PayrollPolicyPermissionTests
{
    // =========================================================
    // Permission contract: constants, definition-provider seed,
    // controller authorization attributes
    // =========================================================

    [Fact]
    public void Permission_Constants_MatchExpectedValues()
    {
        Assert.Equal("HR.PayrollPolicy.View", HRPermissions.PayrollPolicy.View);
        Assert.Equal("HR.PayrollPolicy.Create", HRPermissions.PayrollPolicy.Create);
        Assert.Equal("HR.PayrollPolicy.Update", HRPermissions.PayrollPolicy.Update);
        Assert.Equal("HR.PayrollPolicy.Delete", HRPermissions.PayrollPolicy.Delete);
    }

    [Fact]
    public void DefinitionProvider_YieldsFourPayrollPolicyPermissions_UnderPayrollPolicyGroup()
    {
        var permissions = new HRDefinitionProvider()
            .GetPermissions()
            .ToList();

        var payrollPolicyPermissions = permissions
            .Where(x => x.GroupKey == "PayrollPolicy")
            .ToList();

        Assert.Equal(4, payrollPolicyPermissions.Count);

        var view = Assert.Single(
            payrollPolicyPermissions,
            x => x.Key == HRPermissions.PayrollPolicy.View);

        Assert.Equal("PayrollPolicy", view.GroupKey);
        Assert.Equal("View Payroll Policies", view.Name);

        Assert.Contains(
            payrollPolicyPermissions,
            x => x.Key == HRPermissions.PayrollPolicy.Create);

        Assert.Contains(
            payrollPolicyPermissions,
            x => x.Key == HRPermissions.PayrollPolicy.Update);

        Assert.Contains(
            payrollPolicyPermissions,
            x => x.Key == HRPermissions.PayrollPolicy.Delete);
    }

    [Fact]
    public void DefinitionProvider_Groups_ContainsPayrollPolicyGroup()
    {
        var groups = new HRDefinitionProvider()
            .Groups
            .ToList();

        var group = Assert.Single(groups, x => x.Key == "PayrollPolicy");

        Assert.Equal("Payroll Policies", group.Name);
    }

    [Fact]
    public void Controller_HasClassLevelAuthorize_AndKebabCaseRoute()
    {
        var type = typeof(PayrollPolicyController);

        var classAuthorize = Assert.Single(
            type.GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>());

        Assert.Null(classAuthorize.Policy);

        var route = Assert.Single(
            type.GetCustomAttributes(typeof(RouteAttribute), true)
                .Cast<RouteAttribute>());

        Assert.Equal("api/payroll-policies", route.Template);

        Assert.NotNull(
            type.GetCustomAttribute<ApiControllerAttribute>());
    }

    [Theory]
    [InlineData(nameof(PayrollPolicyController.GetAll), HRPermissions.PayrollPolicy.View, typeof(HttpGetAttribute))]
    [InlineData(nameof(PayrollPolicyController.GetById), HRPermissions.PayrollPolicy.View, typeof(HttpGetAttribute))]
    [InlineData(nameof(PayrollPolicyController.Create), HRPermissions.PayrollPolicy.Create, typeof(HttpPostAttribute))]
    [InlineData(nameof(PayrollPolicyController.Update), HRPermissions.PayrollPolicy.Update, typeof(HttpPutAttribute))]
    [InlineData(nameof(PayrollPolicyController.Delete), HRPermissions.PayrollPolicy.Delete, typeof(HttpDeleteAttribute))]
    public void Controller_Actions_CarryExpectedAuthorizePolicy(
        string actionName,
        string expectedPolicy,
        Type expectedHttpAttribute)
    {
        var method = typeof(PayrollPolicyController)
            .GetMethod(actionName);

        Assert.NotNull(method);

        var authorize = Assert.Single(
            method!.GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(expectedPolicy, authorize.Policy);

        Assert.NotNull(
            method.GetCustomAttribute(expectedHttpAttribute));
    }
}
