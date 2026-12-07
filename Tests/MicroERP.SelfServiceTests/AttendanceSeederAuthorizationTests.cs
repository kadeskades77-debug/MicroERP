using Micro_ERP.Controllers.Admin;
using MicroERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Endpoint protection facts: the runtime seeder endpoint must be reachable
// only by authenticated SuperAdmins via the explicitly registered
// "SuperAdminPortalAccess" named policy (never via a Roles attribute and
// never via the permission policy-name fallback), and must expose exactly
// the documented actions (Run, Status, Preflight) with their pinned
// verbs/templates and no method-level authorization overrides.
public sealed class AttendanceSeederAuthorizationTests
{
    private static readonly Type ControllerType =
        typeof(AttendanceSeederController);

    [Fact]
    public void Controller_ClassLevel_RequiresAuthenticatedUser()
    {
        var authorize = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .ToList();

        Assert.Contains(authorize, a =>
            string.IsNullOrEmpty(a.Roles) &&
            string.IsNullOrEmpty(a.Policy));
    }

    [Fact]
    public void Controller_ClassLevel_RequiresSuperAdminPortalAccessPolicy()
    {
        var policyAuthorize = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .Single(a => !string.IsNullOrEmpty(a.Policy));

        // Exact policy name is part of the contract: it must match the
        // policy registered in Program.cs so the registered policy (not
        // the permission fallback) is resolved.
        Assert.Equal("SuperAdminPortalAccess", policyAuthorize.Policy);
    }

    [Fact]
    public void Controller_NeverDeclaresARoleAndUsesOnlyTheNamedPolicy()
    {
        // Binding decision: access = the SuperAdminPortalAccess policy;
        // no Roles attributes anywhere, and no other policy names that
        // would fall into the permission policy-name fallback.
        var attributes = ControllerType
            .GetCustomAttributes<AuthorizeAttribute>(true)
            .Concat(
                ControllerType
                    .GetMethods(BindingFlags.Public |
                                BindingFlags.Instance |
                                BindingFlags.DeclaredOnly)
                    .SelectMany(m =>
                        m.GetCustomAttributes<AuthorizeAttribute>(true)));

        Assert.NotEmpty(attributes);

        Assert.All(attributes, a =>
        {
            Assert.True(
                string.IsNullOrEmpty(a.Roles),
                $"Unexpected Roles '{a.Roles}' on the seeder endpoint.");

            Assert.True(
                string.IsNullOrEmpty(a.Policy) ||
                a.Policy == "SuperAdminPortalAccess",
                $"Unexpected policy '{a.Policy}' on the seeder endpoint.");
        });
    }

    [Fact]
    public void Controller_RouteTargetsAdminAttendanceSeeder()
    {
        var route = ControllerType
            .GetCustomAttribute<RouteAttribute>();

        Assert.NotNull(route);
        Assert.Equal("api/admin/attendance-seeder", route!.Template);
    }

    [Fact]
    public void Controller_ExposesDocumentedActions()
    {
        var runMethod = ControllerType.GetMethod("Run");

        Assert.NotNull(runMethod);

        var httpPost = runMethod!
            .GetCustomAttribute<HttpPostAttribute>();

        Assert.NotNull(httpPost);
        Assert.Equal("run", httpPost!.Template);

        // Wave 2: the read-only companions keep pinned GET templates.
        var statusMethod = ControllerType.GetMethod("Status");

        Assert.NotNull(statusMethod);

        var statusGet = statusMethod!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(statusGet);
        Assert.Equal("status", statusGet!.Template);

        var preflightMethod = ControllerType.GetMethod("Preflight");

        Assert.NotNull(preflightMethod);

        var preflightGet = preflightMethod!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.NotNull(preflightGet);
        Assert.Equal("preflight", preflightGet!.Template);

        var expected = new[] { "Run", "Status", "Preflight" };

        var publicActions = ControllerType
            .GetMethods(BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
            .Where(m => m.Name != nameof(Object.ToString)
                     && m.Name != "Equals"
                     && m.Name != "GetHashCode"
                     && m.Name != "GetType"
                     && m.Name != "Clone")
            .Select(m => m.Name)
            .ToArray();

        Assert.Equal(
            expected.OrderBy(x => x),
            publicActions.OrderBy(x => x));
    }

    [Fact]
    public void Controller_Actions_DeclareNoMethodLevelAuthorizeAttribute()
    {
        // Class-level policy only: none of the three actions may narrow or
        // widen access with its own AuthorizeAttribute.
        var actions = ControllerType
            .GetMethods(BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
            .Where(m => m.Name != nameof(Object.ToString)
                     && m.Name != "Equals"
                     && m.Name != "GetHashCode"
                     && m.Name != "GetType"
                     && m.Name != "Clone")
            .ToList();

        Assert.Equal(
            new[] { "Preflight", "Run", "Status" },
            actions.Select(m => m.Name).OrderBy(x => x));

        Assert.All(actions, m =>
            Assert.Null(m.GetCustomAttribute<AuthorizeAttribute>()));
    }
}
