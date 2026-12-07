namespace MicroERP.Application.Common.Attendance;

/// <summary>
/// Read-only runtime status for the attendance seeder endpoint
/// (<c>GET /api/admin/attendance-seeder/status</c>).
/// </summary>
public class AttendanceSeederStatusDto
{
    /// <summary>Effective value of <c>AttendanceSeeder:RuntimeEnabled</c>.</summary>
    public bool RuntimeEnabled { get; set; }

    /// <summary>Whether the in-process seeder lease is currently held.</summary>
    public bool IsRunning { get; set; }
}
