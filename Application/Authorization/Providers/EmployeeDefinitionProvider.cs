using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;

namespace MicroERP.Application.Authorization.Providers;

public class EmployeeDefinitionProvider
    : IPermissionDefinitionProvider
{
    public PermissionGroupDefinition Group =>
        new(
            key: "Employee",
            name: "Employee",
            description: "Basic employee permissions.",
            isSystem: true
        );


    public IEnumerable<PermissionDefinition> GetPermissions()
    {
        return
        [
            new(
                groupKey: Group.Key,
                key: EmployeePermissions.Profile.View,
                name: "View Profile",
                description: "Allows employee to view own profile."
            ),
            new(
                groupKey: Group.Key,
                key: EmployeePermissions.Profile.MyAttendance,
                name: " Attendance.My",
                description: "Allows employee to view own Attendance."
            ),

            new(
                groupKey: Group.Key,
                key: EmployeePermissions.Profile.MyActivity,
                name: "My Activity",
                description: "Allows employee to view own activity."
            ),
            new(
                groupKey: Group.Key,
                key: EmployeePermissions.Profile.ChangePassword,
                name: "Change Password",
                description: "Allows employee to change own password."
            ),
            new(
                groupKey: Group.Key,
                key: EmployeePermissions.Profile.MyLeaveBalance,
                name: "My Leave Balance",
                description: "Allows employee to view own leave balance."
            ),
            //==============================EmployeeLeave=======================
             new(
                Group.Key,
                HRPermissions.EmployeeLeave.Create,
                "Create Employee Leave",
                "Allows creating Employee Leave."
            ),
              new(Group.Key,
                HRPermissions.EmployeeLeave.Update,
                "Update Employee Leave",
                "Allows updating Employee Leave."
            ),

            new(Group.Key,
                HRPermissions.EmployeeLeave.Delete,
                "Delete Employee Leave",
                "Allows deleting Employee Leave."
            ),

            //============================== Attendance =======================
            new(
                Group.Key,
                HRPermissions.Attendance.CheckIn,
                "Record Employee Check-In",
                "Allows recording employee check-in."
            ),

            new(
                Group.Key,
                HRPermissions.Attendance.CheckOut,
                "Record Employee Check-Out",
                "Allows recording employee check-out."
            ),
        ];
    }
}