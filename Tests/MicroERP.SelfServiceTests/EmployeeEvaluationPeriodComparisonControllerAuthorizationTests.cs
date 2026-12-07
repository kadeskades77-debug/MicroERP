using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EmployeeEvaluationPeriodComparisonController authorization
// pins: route prefix, the claimed reports/period-comparison
// HttpGet route, HR.EmployeeEvaluation.View on BOTH the class
// and the action (same contract as the Trend/Department
// Summary/Overview controllers), the pinned return type, the
// manual-composition constructor, and the regression pin that
// EmployeeEvaluationOverviewController still exposes exactly
// its three actions. Reflection only - no controller code is
// executed or changed, and no existing file (especially
// EmployeeEvaluationOverviewController and its authorization
// test) is touched by this suite.
// =========================================================
public sealed class EmployeeEvaluationPeriodComparisonControllerAuthorizationTests
{
    private static readonly Type PcControllerType =
        typeof(EmployeeEvaluationPeriodComparisonController);

    private const string ExpectedViewPolicy =
        "HR.EmployeeEvaluation.View";

    private const string ExpectedRoutePrefix =
        "api/employee-evaluations";

    private const string ExpectedActionRoute =
        "reports/period-comparison";

    // ---------------------------------------------------------
    // Class-level contract
    // ---------------------------------------------------------

    [Fact]
    public void PcController_RoutePrefix_IsPinned()
    {
        var route = PcControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(ExpectedRoutePrefix, route!.Template);
    }

    [Fact]
    public void PcController_ClassLevelAuthorize_UsesViewPolicy()
    {
        var authorize = PcControllerType
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void PcController_ClassLevel_NoWeakerAuthorizeWithoutPolicy()
    {
        // A bare [Authorize] without a policy at class level would
        // not satisfy the read-permission contract on its own; the
        // class must declare the View policy directly.
        var authors = PcControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .ToList();

        Assert.Single(authors);
        Assert.Equal(ExpectedViewPolicy, authors[0].Policy);
    }

    [Fact]
    public void PcController_IsApiController()
    {
        Assert.NotNull(
            PcControllerType
                .GetCustomAttribute<ApiControllerAttribute>());
    }

    [Fact]
    public void PcController_Ctor_ManuallyComposesQueries()
    {
        // Manual composition pattern (Trend
        // EmployeeEvaluationTrendReportController.cs:39-49):
        // (IApplicationDbContext, IEvaluationCalculationService)
        // - DependencyInjection.cs is never edited.
        var ctor = PcControllerType.GetConstructor(
            new[]
            {
                typeof(IApplicationDbContext),
                typeof(IEvaluationCalculationService),
            });

        Assert.NotNull(ctor);
    }


    // ---------------------------------------------------------
    // GetPeriodComparison action contract
    // ---------------------------------------------------------

    [Fact]
    public void GetPeriodComparison_ActionExists()
    {
        var method = PcControllerType.GetMethod(
            "GetPeriodComparison");

        Assert.NotNull(method);
    }

    [Fact]
    public void GetPeriodComparison_RequiresViewPolicy()
    {
        var method = PcControllerType.GetMethod(
            "GetPeriodComparison");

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
    public void GetPeriodComparison_UsesHttpGetReportsPeriodComparisonRoute()
    {
        var method = PcControllerType.GetMethod(
            "GetPeriodComparison");

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedActionRoute, httpGet!.Template);
    }

    [Fact]
    public void GetPeriodComparison_ReturnType_IsPinned()
    {
        var method = PcControllerType.GetMethod(
            "GetPeriodComparison");

        Assert.NotNull(method);

        // Async action: the runtime return type is Task<T> of the
        // declared ActionResult<Result<PeriodComparisonDto>>.
        Assert.Equal(
            typeof(Task<ActionResult<Result<PeriodComparisonDto>>>),
            method!.ReturnType);
    }

    [Fact]
    public void GetPeriodComparison_BindsPeriodComparisonFilterFromQuery()
    {
        var method = PcControllerType.GetMethod(
            "GetPeriodComparison");

        Assert.NotNull(method);

        var parameters = method!.GetParameters();

        Assert.Equal(2, parameters.Length);
        Assert.Equal(
            typeof(PeriodComparisonFilterDto),
            parameters[0].ParameterType);
        Assert.Equal(
            typeof(CancellationToken),
            parameters[1].ParameterType);

        Assert.NotNull(
            parameters[0]
                .GetCustomAttribute<FromQueryAttribute>());
    }

    [Fact]
    public void PcController_OnlyPeriodComparisonActionExists()
    {
        // This controller claims reports/period-comparison ONLY -
        // every other Overview read endpoint stays with its own
        // controller (EmployeeEvaluationOverviewController is
        // pinned to exactly three actions elsewhere and must
        // never grow a period-comparison action).
        var actions = PcControllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null
                     || m.GetCustomAttribute<HttpPostAttribute>() != null
                     || m.GetCustomAttribute<HttpPutAttribute>() != null
                     || m.GetCustomAttribute<HttpDeleteAttribute>() != null)
            .Select(m => m.Name)
            .ToList();

        Assert.Equal(new[] { "GetPeriodComparison" }, actions);
    }


    // ---------------------------------------------------------
    // Regression: EmployeeEvaluationOverviewController still
    // exposes EXACTLY its three pinned actions (Coverage,
    // Distribution, Summary) - same assertion pattern as
    // OverviewController_OnlyExpectedOverviewActionsExist in
    // EmployeeEvaluationOverviewControllerAuthorizationTests.cs,
    // duplicated here without modifying that file.
    // ---------------------------------------------------------

    [Fact]
    public void OverviewController_StillExposesExactlyThreeOverviewActions()
    {
        var overviewControllerType =
            typeof(EmployeeEvaluationOverviewController);

        var actions = overviewControllerType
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
