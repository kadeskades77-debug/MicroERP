using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EmployeeEvaluationDepartmentSummaryController authorization and
// route pins (design section 15 11.2 "Authorization pins" row +
// section 9.3 verdict: every new Overview read endpoint reuses
// HR.EmployeeEvaluation.View; no new permission). Reflection only -
// no controller code is executed or changed. The
// `reports/department-summary` route is claimed by THIS controller
// alone; EmployeeEvaluationOverviewController keeps its pinned
// single GetOverviewCoverage action (never touched here).
// =========================================================
public sealed class EmployeeEvaluationDepartmentSummaryControllerAuthorizationTests
{
    private static readonly Type ControllerType =
        typeof(EmployeeEvaluationDepartmentSummaryController);

    private static readonly MethodInfo ActionMethod =
        ControllerType.GetMethod("GetDepartmentSummary")!;

    private const string ExpectedViewPolicy =
        "HR.EmployeeEvaluation.View";

    private const string ExpectedRoutePrefix =
        "api/employee-evaluations";

    private const string ExpectedActionRoute =
        "reports/department-summary";

    // ---------------------------------------------------------
    // Class-level contract
    // ---------------------------------------------------------

    [Fact]
    public void DpController_RoutePrefix_IsPinned()
    {
        var route = ControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(ExpectedRoutePrefix, route!.Template);
    }

    [Fact]
    public void DpController_ClassLevelAuthorize_UsesViewPolicy()
    {
        var authorize = ControllerType
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void DpController_ClassLevel_NoWeakerAuthorizeWithoutPolicy()
    {
        // A bare [Authorize] without a policy at class level would
        // not satisfy the read-permission contract on its own; the
        // class must declare the View policy directly.
        var authors = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .ToList();

        Assert.Single(authors);
        Assert.Equal(ExpectedViewPolicy, authors[0].Policy);
    }

    [Fact]
    public void DpController_IsApiController()
    {
        Assert.NotNull(
            ControllerType
                .GetCustomAttribute<ApiControllerAttribute>());
    }


    // ---------------------------------------------------------
    // Action contract
    // ---------------------------------------------------------

    [Fact]
    public void DpController_HasExactlyOneAction()
    {
        var actions = ControllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null
                     || m.GetCustomAttribute<HttpPostAttribute>() != null
                     || m.GetCustomAttribute<HttpPutAttribute>() != null
                     || m.GetCustomAttribute<HttpDeleteAttribute>() != null)
            .Select(m => m.Name)
            .ToList();

        Assert.Equal(new[] { "GetDepartmentSummary" }, actions);
    }

    [Fact]
    public void DpAction_RequiresViewPolicy()
    {
        Assert.NotNull(ActionMethod);

        var authorize = ActionMethod!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(ExpectedViewPolicy, authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void DpAction_UsesHttpGetDepartmentSummaryRoute()
    {
        Assert.NotNull(ActionMethod);

        var httpGet = ActionMethod!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal(ExpectedActionRoute, httpGet!.Template);
    }

    [Fact]
    public void DpAction_BindsFilterFromQuery()
    {
        Assert.NotNull(ActionMethod);

        var parameters = ActionMethod!.GetParameters();

        Assert.Equal(2, parameters.Length);

        var filterParameter = parameters[0];

        Assert.Equal(
            typeof(DepartmentSummaryFilterDto),
            filterParameter.ParameterType);

        Assert.NotNull(
            filterParameter
                .GetCustomAttribute<FromQueryAttribute>());

        Assert.Equal(
            typeof(CancellationToken),
            parameters[1].ParameterType);
    }

    [Fact]
    public void DpAction_ReturnsOkOfResultListOfDepartmentSummaryRowDto()
    {
        Assert.NotNull(ActionMethod);

        // Task<ActionResult<Result<List<DepartmentSummaryRowDto>>>>
        var returnType = ActionMethod!.ReturnType;

        Assert.True(
            returnType.IsGenericType &&
            returnType.GetGenericTypeDefinition() ==
                typeof(Task<>),
            $"Unexpected return type {returnType}.");

        var actionResultOfResult =
            returnType.GetGenericArguments()[0];

        Assert.True(
            actionResultOfResult.IsGenericType &&
            actionResultOfResult.GetGenericTypeDefinition() ==
                typeof(ActionResult<>),
            $"Unexpected return type {actionResultOfResult}.");

        var resultOfRows =
            actionResultOfResult.GetGenericArguments()[0];

        Assert.True(
            resultOfRows.IsGenericType &&
            resultOfRows.GetGenericTypeDefinition() ==
                typeof(Result<>),
            $"Unexpected return type {resultOfRows}.");

        var listOfRows = resultOfRows.GetGenericArguments()[0];

        Assert.True(
            listOfRows.IsGenericType &&
            listOfRows.GetGenericTypeDefinition() ==
                typeof(List<>),
            $"Unexpected return type {listOfRows}.");

        Assert.Equal(
            typeof(DepartmentSummaryRowDto),
            listOfRows.GetGenericArguments()[0]);
    }
}
