using Micro_ERP.Controllers.Attendance;
using MicroERP.Application.Authorization.Permissions;
using Microsoft.AspNetCore.Authorization;
using System.Reflection;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class AttendanceTestControllerAuthorizationTests
{
    [Fact]
    public void AttendanceUpdatePermission_ConstantValue_IsStable()
    {
        Assert.Equal("HR.Attendance.Update", HRPermissions.Attendance.Update);
    }

    [Fact]
    public void AttendanceTestController_RequiresAttendanceUpdatePolicy()
    {
        var authorize = typeof(AttendanceTestController)
            .GetCustomAttributes<AuthorizeAttribute>()
            .FirstOrDefault();

        Assert.NotNull(authorize);
        Assert.Equal(HRPermissions.Attendance.Update, authorize!.Policy);
    }

    [Fact]
    public void AttendanceTestController_ExposesOnlyTheThreeKnownMutationActions()
    {
        var expected = new[] { "Process", "RecalculateDay", "RecalculateMonth" };

        var actions = typeof(AttendanceTestController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.Name != nameof(Object.ToString)
                     && m.Name != "Equals"
                     && m.Name != "GetHashCode"
                     && m.Name != "GetType"
                     && m.Name != "Clone")
            .Select(m => m.Name)
            .ToArray();

        Assert.Equal(expected.OrderBy(x => x), actions.OrderBy(x => x));
    }

    [Fact]
    public void AttendanceTestController_Mutations_HaveNoWeakerActionLevelOverride()
    {
        var methods = typeof(AttendanceTestController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        foreach (var method in methods)
        {
            var actionAuthorize = method
                .GetCustomAttributes<AuthorizeAttribute>()
                .FirstOrDefault();

            if (actionAuthorize is null)
            {
                continue;
            }

            Assert.Equal(HRPermissions.Attendance.Update, actionAuthorize.Policy);
        }
    }
}
