using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EmployeeEvaluation read-permission foundation (design section
// 15 11.2 "Authorization pins" row). Pins the View/Export
// permission constant values and establishes the read-only
// reflection pattern over an existing controller action
// (EmployeeEvaluationQueriesController.GetStatistics) that the
// later Overview controller pins reuse: policy constant equality,
// class route prefix and action route. No controller code is
// executed or changed.
// =========================================================
public sealed class EmployeeEvaluationViewPermissionPinTests
{
    private static readonly Type QueriesControllerType =
        typeof(EmployeeEvaluationQueriesController);

    private const string ExpectedViewPolicy =
        "HR.EmployeeEvaluation.View";

    private const string ExpectedExportPolicy =
        "HR.EmployeeEvaluation.Export";

    // ---------------------------------------------------------
    // Permission constant values
    // ---------------------------------------------------------

    [Fact]
    public void ViewPermission_ConstantValue_IsPinned()
    {
        Assert.Equal(
            ExpectedViewPolicy,
            HRPermissions.EmployeeEvaluation.View);
    }

    [Fact]
    public void ExportPermission_ConstantValue_IsPinned()
    {
        Assert.Equal(
            ExpectedExportPolicy,
            HRPermissions.EmployeeEvaluation.Export);
    }

    [Fact]
    public void ViewAndExport_AreDistinctPermissions()
    {
        Assert.NotEqual(
            HRPermissions.EmployeeEvaluation.View,
            HRPermissions.EmployeeEvaluation.Export);

        Assert.NotEqual(ExpectedViewPolicy, ExpectedExportPolicy);
    }

    // ---------------------------------------------------------
    // Reflection pattern over an existing read action
    // ---------------------------------------------------------

    [Fact]
    public void GetStatistics_ReadAction_RequiresViewPolicy()
    {
        var method = QueriesControllerType.GetMethod(
            nameof(EmployeeEvaluationQueriesController.GetStatistics));

        Assert.NotNull(method);

        var authorize = method!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(
            ExpectedViewPolicy,
            authorize!.Policy);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.View,
            authorize.Policy);
    }

    [Fact]
    public void GetStatistics_ReadAction_UsesHttpGetStatisticsRoute()
    {
        var method = QueriesControllerType.GetMethod(
            nameof(EmployeeEvaluationQueriesController.GetStatistics));

        Assert.NotNull(method);

        var httpGet = method!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(httpGet);
        Assert.Equal("statistics", httpGet!.Template);
    }

    [Fact]
    public void QueriesController_RoutePrefix_IsPinned()
    {
        var route = QueriesControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(
            "api/employee-evaluations",
            route!.Template);
    }
}
