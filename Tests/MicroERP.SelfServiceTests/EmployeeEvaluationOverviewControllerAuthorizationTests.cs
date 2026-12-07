using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EmployeeEvaluationOverviewController authorization pins
// (design section 15 11.2 "Authorization pins" row + section
//  9.3 verdict: every new Overview read endpoint reuses
//  HR.EmployeeEvaluation.View; no new permission). Reflection
//  only - no controller code is executed or changed.
// =========================================================
public sealed class EmployeeEvaluationOverviewControllerAuthorizationTests
{
    private static readonly Type OverviewControllerType =
        typeof(EmployeeEvaluationOverviewController);

    private const string ExpectedViewPolicy =
        "HR.EmployeeEvaluation.View";

    private const string ExpectedRoutePrefix =
        "api/employee-evaluations";

    private const string ExpectedCoverageRoute =
        "reports/overview/coverage";

    private const string ExpectedSummaryRoute =
        "reports/overview/summary";

    private const string ExpectedDistributionRoute =
        "reports/overview/distribution";

    // ---------------------------------------------------------
    // Class-level contract
    // ---------------------------------------------------------

    [Fact]
    public void OverviewController_RoutePrefix_IsPinned()
    {
        var route = OverviewControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(ExpectedRoutePrefix, route!.Template);
    }

    [Fact]
    public void OverviewController_ClassLevelAuthorize_UsesViewPolicy()
    {
        var authorize = OverviewControllerType
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void OverviewController_ClassLevel_NoWeakerAuthorizeWithoutPolicy()
    {
        // A bare [Authorize] without a policy at class level would
        // not satisfy the Overview read-permission contract on its
        // own; the class must declare the View policy directly.
        var authors = OverviewControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .ToList();

        Assert.Single(authors);
        Assert.Equal(ExpectedViewPolicy, authors[0].Policy);
    }

    [Fact]
    public void OverviewController_IsApiController()
    {
        Assert.NotNull(
            OverviewControllerType
                .GetCustomAttribute<ApiControllerAttribute>());
    }

    // ---------------------------------------------------------
    // Coverage action contract
    // ---------------------------------------------------------

    [Fact]
    public void GetOverviewCoverage_ActionExists()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewCoverage");

        Assert.NotNull(method);
    }

    [Fact]
    public void GetOverviewCoverage_RequiresViewPolicy()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewCoverage");

        Assert.NotNull(method);

        var authorize = method!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void GetOverviewCoverage_UsesHttpGetOverviewCoverageRoute()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewCoverage");

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedCoverageRoute, httpGet!.Template);
    }

    // ---------------------------------------------------------
    // Summary action contract (Window 3.6 integration)
    // ---------------------------------------------------------

    [Fact]
    public void GetOverviewSummary_ActionExists()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewSummary");

        Assert.NotNull(method);
    }

    [Fact]
    public void GetOverviewSummary_RequiresViewPolicy()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewSummary");

        Assert.NotNull(method);

        var authorize = method!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void GetOverviewSummary_UsesHttpGetOverviewSummaryRoute()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewSummary");

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedSummaryRoute, httpGet!.Template);
    }

    // ---------------------------------------------------------
    // Distribution action contract (Window 3.6 integration)
    // ---------------------------------------------------------

    [Fact]
    public void GetOverviewDistribution_ActionExists()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewDistribution");

        Assert.NotNull(method);
    }

    [Fact]
    public void GetOverviewDistribution_RequiresViewPolicy()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewDistribution");

        Assert.NotNull(method);

        var authorize = method!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void GetOverviewDistribution_UsesHttpGetOverviewDistributionRoute()
    {
        var method = OverviewControllerType.GetMethod(
            "GetOverviewDistribution");

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedDistributionRoute, httpGet!.Template);
    }

    // ---------------------------------------------------------
    // Controller action set
    // ---------------------------------------------------------

    [Fact]
    public void OverviewController_OnlyExpectedOverviewActionsExist()
    {
        // Window 1 delivers the coverage endpoint; Window 3.6
        // integration adds the summary and distribution read
        // actions. Department/trend/detail actions arrive with
        // their own later endpoint phases, and the Top/Low
        // ranking contract lives on its own controller.
        var actions = OverviewControllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null
                     || m.GetCustomAttribute<HttpPostAttribute>() != null
                     || m.GetCustomAttribute<HttpPutAttribute>() != null
                     || m.GetCustomAttribute<HttpDeleteAttribute>() != null)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            new[]
            {
                "GetOverviewCoverage",
                "GetOverviewDistribution",
                "GetOverviewSummary"
            },
            actions);
    }
}
