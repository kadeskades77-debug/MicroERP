namespace MicroERP.Application.Authorization.Permissions;

public static class EmployeePermissions
{
    public static class Profile
    {
        public const string View =
            "Profile.ViewProfile";

        public const string MyAttendance =
            "Attendance.My";

        public const string MyActivity =
            "Profile.MyActivity";

        public const string ChangePassword =
            "Profile.ChangePassword";

        public const string MyLeaveBalance =
            "Leave.MyBalance";
    }

    public static class Payslip
    {
        public const string My =
            "Payroll.MyPayslip";
    }

    public static class BankAccount
    {
        public const string My =
            "BankAccount.My";
    }
}