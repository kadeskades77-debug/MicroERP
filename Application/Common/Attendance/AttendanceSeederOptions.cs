namespace MicroERP.Application.Common.Attendance;

/// <summary>
/// Fail-closed configuration for the runtime attendance-seeder endpoint
/// (<c>POST /api/admin/attendance-seeder/run</c>). The endpoint refuses to
/// run unless <see cref="RuntimeEnabled"/> is explicitly set to true in
/// configuration (for example
/// <c>AttendanceSeeder__RuntimeEnabled=true</c>); the default is false, so
/// an unconfigured application never seeds. Startup binds and validates the
/// section so a malformed value fails fast.
/// </summary>
public class AttendanceSeederOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "AttendanceSeeder";

    /// <summary>
    /// Master switch for the runtime seeder endpoint. Defaults to false and
    /// must be flipped deliberately in the target environment; never set
    /// this in an environment that points at real application data.
    /// </summary>
    public bool RuntimeEnabled { get; set; }
}
