using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Application.Features.EmployeeEvaluations.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EmployeeEvaluationTrendReportController authorization pins
// (Overview Group 4 - Phase B): route prefix, the claimed
// reports/trend HttpGet route, HR.EmployeeEvaluation.View on
// BOTH the class and the action (same contract as
// EmployeeEvaluationOverviewController), the pinned return type,
// and the manual-composition constructor. Reflection only -
// no controller code is executed or changed, and no existing
// file (especially EmployeeEvaluationOverviewController and its
// authorization test) is touched by this suite.
// =========================================================
public sealed class EmployeeEvaluationTrendControllerAuthorizationTests
{
    private static readonly Type TrendControllerType =
        typeof(EmployeeEvaluationTrendReportController);

    private const string ExpectedViewPolicy =
        "HR.EmployeeEvaluation.View";

    private const string ExpectedRoutePrefix =
        "api/employee-evaluations";

    private const string ExpectedTrendRoute =
        "reports/trend";

    // ---------------------------------------------------------
    // Class-level contract
    // ---------------------------------------------------------

    [Fact]
    public void TrendController_RoutePrefix_IsPinned()
    {
        var route = TrendControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(ExpectedRoutePrefix, route!.Template);
    }

    [Fact]
    public void TrendController_ClassLevelAuthorize_UsesViewPolicy()
    {
        var authorize = TrendControllerType
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void TrendController_ClassLevel_NoWeakerAuthorizeWithoutPolicy()
    {
        var authors = TrendControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .ToList();

        Assert.Single(authors);
        Assert.Equal(ExpectedViewPolicy, authors[0].Policy);
    }

    [Fact]
    public void TrendController_IsApiController()
    {
        Assert.NotNull(
            TrendControllerType
                .GetCustomAttribute<ApiControllerAttribute>());
    }

    [Fact]
    public void TrendController_Ctor_ManuallyComposesQueries()
    {
        // Manual composition pattern (TopLow lines 17-37):
        // (IApplicationDbContext, IEvaluationCalculationService)
        // - DependencyInjection.cs is never edited.
        var ctor = TrendControllerType.GetConstructor(
            new[]
            {
                typeof(IApplicationDbContext),
                typeof(IEvaluationCalculationService),
            });

        Assert.NotNull(ctor);
    }


    // ---------------------------------------------------------
    // GetTrend action contract
    // ---------------------------------------------------------

    [Fact]
    public void GetTrend_ActionExists()
    {
        var method = TrendControllerType.GetMethod("GetTrend");

        Assert.NotNull(method);
    }

    [Fact]
    public void GetTrend_RequiresViewPolicy()
    {
        var method = TrendControllerType.GetMethod("GetTrend");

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
    public void GetTrend_UsesHttpGetReportsTrendRoute()
    {
        var method = TrendControllerType.GetMethod("GetTrend");

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedTrendRoute, httpGet!.Template);
    }

    [Fact]
    public void GetTrend_ReturnType_IsPinned()
    {
        var method = TrendControllerType.GetMethod("GetTrend");

        Assert.NotNull(method);

        // Async action: the runtime return type is Task<T> of the
        // declared ActionResult<Result<List<TrendPointDto>>>.
        Assert.Equal(
            typeof(Task<ActionResult<Result<List<TrendPointDto>>>>),
            method!.ReturnType);
    }

    [Fact]
    public void GetTrend_BindsTrendFilterFromQuery()
    {
        var method = TrendControllerType.GetMethod("GetTrend");

        Assert.NotNull(method);

        var parameters = method!.GetParameters();

        Assert.Equal(2, parameters.Length);
        Assert.Equal(
            typeof(TrendReportFilterDto),
            parameters[0].ParameterType);
        Assert.Equal(
            typeof(CancellationToken),
            parameters[1].ParameterType);

        Assert.NotNull(
            parameters[0]
                .GetCustomAttribute<FromQueryAttribute>());
    }

    [Fact]
    public void TrendController_OnlyTrendActionExists()
    {
        // This controller claims reports/trend ONLY - every other
        // Overview read endpoint stays with its own controller
        // (EmployeeEvaluationOverviewController is pinned to
        // exactly ["GetOverviewCoverage"] elsewhere and must
        // never grow a trend action).
        var actions = TrendControllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null
                     || m.GetCustomAttribute<HttpPostAttribute>() != null
                     || m.GetCustomAttribute<HttpPutAttribute>() != null
                     || m.GetCustomAttribute<HttpDeleteAttribute>() != null)
            .Select(m => m.Name)
            .ToList();

        Assert.Equal(new[] { "GetTrend" }, actions);
    }


    // ---------------------------------------------------------
    // Interface contract: GetTrendAsync is intentionally NOT
    // part of IEmployeeEvaluationQueries (never edited)
    // ---------------------------------------------------------

    [Fact]
    public void GetTrendAsync_IsNotDeclaredOnIEmployeeEvaluationQueries()
    {
        Assert.Null(
            typeof(IEmployeeEvaluationQueries)
                .GetMethod("GetTrendAsync"));

        Assert.NotNull(
            typeof(EmployeeEvaluationQueries)
                .GetMethod("GetTrendAsync"));
    }
}
