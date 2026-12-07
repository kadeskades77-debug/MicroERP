using Micro_ERP.Controllers.EmployeeEvaluations;
using MicroERP.Application.Authorization.DTOs;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Reflection;
using System.Security.Claims;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Endpoint protection facts for the self-service evaluation surface:
// every self/* action stays behind HR.EmployeeEvaluation.SelfEvaluate, the
// pinned template-discovery routes reuse the HR read DTOs without any
// administrative operation, and the HR templates controller keeps its View
// gated GETs untouched.
public sealed class SelfEvaluationControllerAuthorizationTests
{
    private static readonly Type SelfControllerType =
        typeof(EmployeeSelfEvaluationsController);

    private static readonly Type HrTemplatesControllerType =
        typeof(EvaluationTemplatesController);

    private static readonly string[] ExpectedSelfActions =
    [
        nameof(EmployeeSelfEvaluationsController.GetTemplates),
        nameof(EmployeeSelfEvaluationsController.GetTemplateById),
        nameof(EmployeeSelfEvaluationsController.GetPeriods),
        nameof(EmployeeSelfEvaluationsController.GetMySelfEvaluation),
        nameof(EmployeeSelfEvaluationsController.Create),
        nameof(EmployeeSelfEvaluationsController.Update),
        nameof(EmployeeSelfEvaluationsController.Submit),
    ];

    private static IEnumerable<MethodInfo> SelfActions()
        => SelfControllerType
            .GetMethods(BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
            .Where(m => m.Name != nameof(Object.ToString)
                     && m.Name != "Equals"
                     && m.Name != "GetHashCode"
                     && m.Name != "GetType"
                     && m.Name != "Clone");

    // ---------------------------------------------------------
    // Policy metadata
    // ---------------------------------------------------------

    [Fact]
    public void SelfEvaluatePermission_ConstantValue_IsStable()
    {
        Assert.Equal(
            "HR.EmployeeEvaluation.SelfEvaluate",
            HRPermissions.EmployeeEvaluation.SelfEvaluate);
    }

    [Fact]
    public void SelfController_RoutePrefix_IsPinned()
    {
        var route = SelfControllerType.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(
            "api/employee-evaluations/self",
            route!.Template);
    }

    [Fact]
    public void SelfController_AllActions_RequireSelfEvaluatePolicy()
    {
        foreach (var action in SelfActions())
        {
            var authorize = action
                .GetCustomAttributes<AuthorizeAttribute>()
                .FirstOrDefault();

            Assert.NotNull(authorize);
            Assert.Equal(
                HRPermissions.EmployeeEvaluation.SelfEvaluate,
                authorize!.Policy);
        }
    }

    [Fact]
    public void SelfController_ClassLevel_DoesNotDeclareAWeakerPolicy()
    {
        var classAuthorize = SelfControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .ToList();

        Assert.All(classAuthorize, a =>
            Assert.Equal(
                HRPermissions.EmployeeEvaluation.SelfEvaluate,
                a.Policy));
    }

    [Fact]
    public void SelfController_ExposesExactlyTheKnownActions()
    {
        var actions = SelfActions()
            .Select(m => m.Name)
            .ToArray();

        Assert.Equal(
            ExpectedSelfActions.OrderBy(x => x),
            actions.OrderBy(x => x));
    }

    // ---------------------------------------------------------
    // Pinned template-discovery contract
    // ---------------------------------------------------------

    [Fact]
    public void SelfTemplatesListEndpoint_UsesPinnedRouteVerbAndPolicy()
    {
        var method = SelfControllerType.GetMethod(
            nameof(EmployeeSelfEvaluationsController.GetTemplates));

        Assert.NotNull(method);

        var httpGet = method!.GetCustomAttribute<HttpGetAttribute>();
        Assert.NotNull(httpGet);
        Assert.Equal("templates", httpGet!.Template);

        var authorize = method.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.SelfEvaluate,
            authorize!.Policy);
    }

    [Fact]
    public void SelfTemplateByIdEndpoint_UsesPinnedRouteVerbAndPolicy()
    {
        var method = SelfControllerType.GetMethod(
            nameof(EmployeeSelfEvaluationsController.GetTemplateById));

        Assert.NotNull(method);

        var httpGet = method!.GetCustomAttribute<HttpGetAttribute>();
        Assert.NotNull(httpGet);
        Assert.Equal("templates/{id:int}", httpGet!.Template);

        var authorize = method.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal(
            HRPermissions.EmployeeEvaluation.SelfEvaluate,
            authorize!.Policy);
    }

    [Fact]
    public void SelfTemplateEndpoints_ReturnSameDtoShapesAsHrEndpoints()
    {
        var selfList = SelfControllerType.GetMethod(
            nameof(EmployeeSelfEvaluationsController.GetTemplates))!;
        var hrList = HrTemplatesControllerType.GetMethod(
            nameof(EvaluationTemplatesController.GetAll))!;

        var selfById = SelfControllerType.GetMethod(
            nameof(EmployeeSelfEvaluationsController.GetTemplateById))!;
        var hrById = HrTemplatesControllerType.GetMethod(
            nameof(EvaluationTemplatesController.GetById))!;

        Assert.Equal(hrList.ReturnType, selfList.ReturnType);
        Assert.Equal(hrById.ReturnType, selfById.ReturnType);

        Assert.Equal(
            typeof(Task<ActionResult<Result<List<EvaluationTemplateDto>>>>),
            selfList.ReturnType);
        Assert.Equal(
            typeof(Task<ActionResult<Result<EvaluationTemplateDto>>>),
            selfById.ReturnType);
    }

    // ---------------------------------------------------------
    // No administrative template operations under self/*
    // ---------------------------------------------------------

    [Fact]
    public void SelfController_HasNoTemplateMutationOperations()
    {
        var mutations = SelfActions()
            .Select(m => new
            {
                Method = m.Name,
                Post = m.GetCustomAttribute<HttpPostAttribute>(),
                Put = m.GetCustomAttribute<HttpPutAttribute>(),
                Delete = m.GetCustomAttribute<HttpDeleteAttribute>(),
            })
            .Where(a => a.Post is not null ||
                        a.Put is not null ||
                        a.Delete is not null)
            .ToList();

        Assert.NotEmpty(mutations);

        foreach (var mutation in mutations)
        {
            var templates = new[]
            {
                mutation.Post?.Template,
                mutation.Put?.Template,
                mutation.Delete?.Template,
            };

            Assert.DoesNotContain(
                templates,
                t => t is not null &&
                     t.Contains("template", StringComparison.OrdinalIgnoreCase));
        }

        var expectedMutations = new[]
        {
            nameof(EmployeeSelfEvaluationsController.Create),
            nameof(EmployeeSelfEvaluationsController.Update),
            nameof(EmployeeSelfEvaluationsController.Submit),
        };

        Assert.Equal(
            expectedMutations.OrderBy(x => x),
            mutations.Select(m => m.Method).OrderBy(x => x));
    }

    // ---------------------------------------------------------
    // HR controller stays View gated for reads
    // ---------------------------------------------------------

    [Fact]
    public void HrTemplatesController_RoutePrefix_IsUnchanged()
    {
        var route = HrTemplatesControllerType.GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal(
            "api/employee-evaluations/templates",
            route!.Template);
    }

    [Fact]
    public void HrTemplatesController_GetActions_StillRequireViewPolicy()
    {
        var reads = new[]
        {
            nameof(EvaluationTemplatesController.GetAll),
            nameof(EvaluationTemplatesController.GetById),
        };

        foreach (var name in reads)
        {
            var method = HrTemplatesControllerType.GetMethod(name);
            Assert.NotNull(method);

            var authorize = method!
                .GetCustomAttribute<AuthorizeAttribute>();

            Assert.NotNull(authorize);
            Assert.Equal(
                HRPermissions.EmployeeEvaluation.View,
                authorize!.Policy);
        }
    }

    [Fact]
    public void HrTemplatesController_Mutations_KeepTheirPolicies()
    {
        var expected = new Dictionary<string, string>
        {
            [nameof(EvaluationTemplatesController.Create)] =
                HRPermissions.EmployeeEvaluation.Create,
            [nameof(EvaluationTemplatesController.Update)] =
                HRPermissions.EmployeeEvaluation.Update,
            [nameof(EvaluationTemplatesController.Delete)] =
                HRPermissions.EmployeeEvaluation.Delete,
            [nameof(EvaluationTemplatesController.Activate)] =
                HRPermissions.EmployeeEvaluation.Update,
            [nameof(EvaluationTemplatesController.Deactivate)] =
                HRPermissions.EmployeeEvaluation.Update,
        };

        foreach (var pair in expected)
        {
            var method = HrTemplatesControllerType.GetMethod(pair.Key);
            Assert.NotNull(method);

            var authorize = method!
                .GetCustomAttribute<AuthorizeAttribute>();

            Assert.NotNull(authorize);
            Assert.Equal(pair.Value, authorize!.Policy);
        }
    }

    // ---------------------------------------------------------
    // Runtime evaluation of the SelfEvaluate policy
    // ---------------------------------------------------------

    [Fact]
    public async Task SelfEvaluatePolicy_GrantsUserHoldingPermission()
    {
        var authorized = await IsAuthorizedAsync(
            "user-1",
            HRPermissions.EmployeeEvaluation.SelfEvaluate);

        Assert.True(authorized);
    }

    [Fact]
    public async Task SelfEvaluatePolicy_DeniesUserWithoutSelfEvaluate()
    {
        // View-only users must not reach self-service endpoints.
        var authorized = await IsAuthorizedAsync(
            HRPermissions.EmployeeEvaluation.View);

        Assert.False(authorized);
    }

    [Fact]
    public async Task SelfEvaluatePolicy_DeniesUserWithNoPermissions()
    {
        var authorized = await IsAuthorizedAsync();

        Assert.False(authorized);
    }

    [Fact]
    public async Task SelfEvaluatePolicy_DeniesUserWithoutIdentity()
    {
        var authorized = await IsAuthorizedAsync(
            userId: null,
            HRPermissions.EmployeeEvaluation.SelfEvaluate);

        Assert.False(authorized);
    }

    private static async Task<bool> IsAuthorizedAsync(
        params string[] permissions)
        => await IsAuthorizedAsync("user-1", permissions);

    private static async Task<bool> IsAuthorizedAsync(
        string? userId,
        params string[] permissions)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddAuthorization();

        services.AddSingleton<IOptions<AuthorizationOptions>>(
            Options.Create(new AuthorizationOptions()));
        services.AddSingleton<IAuthorizationPolicyProvider>(
            sp => new PermissionPolicyProvider(
                sp.GetRequiredService<IOptions<AuthorizationOptions>>()));
        services.AddSingleton<IAuthorizationManager>(
            new FakeAuthorizationManager(permissions));
        services.AddSingleton<PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler>(sp =>
            sp.GetRequiredService<PermissionAuthorizationHandler>());

        using var provider = services.BuildServiceProvider();

        var authorization =
            provider.GetRequiredService<IAuthorizationService>();

        var identity = userId is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)],
                "TestAuth");

        var user = new ClaimsPrincipal(identity);

        var result = await authorization.AuthorizeAsync(
            user,
            resource: null,
            HRPermissions.EmployeeEvaluation.SelfEvaluate);

        return result.Succeeded;
    }

    private sealed class FakeAuthorizationManager(
        IEnumerable<string> permissions) : IAuthorizationManager
    {
        private readonly HashSet<string> _permissions =
            new(permissions, StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyList<string>> GetPermissionsByUserAsync(
            string userId)
            => Task.FromResult<IReadOnlyList<string>>(
                _permissions.ToList());

        public Task<Result<List<EffectivePermissionDto>>>
            GetEffectivePermissionsDetailsAsync(
                string userId,
                CancellationToken cancellationToken = default)
            => Task.FromResult(
                Result<List<EffectivePermissionDto>>.Succeeded(
                    new List<EffectivePermissionDto>()));

        public Task ClearUserPermissionsCacheAsync(string userId)
            => Task.CompletedTask;

        public Task ClearUsersPermissionsCacheAsync(
            IEnumerable<string> userIds)
            => Task.CompletedTask;

        public Task ClearRoleUsersPermissionsCacheAsync(
            string roleId,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
