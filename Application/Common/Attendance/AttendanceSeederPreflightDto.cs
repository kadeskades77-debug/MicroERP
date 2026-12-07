namespace MicroERP.Application.Common.Attendance;

/// <summary>
/// Read-only preflight evaluation of the attendance seeder gates
/// (<c>GET /api/admin/attendance-seeder/preflight</c>); mirrors the
/// checks performed by <c>POST /api/admin/attendance-seeder/run</c>
/// without acquiring the lease or invoking the seeder.
/// </summary>
public class AttendanceSeederPreflightDto
{
    /// <summary>Effective value of <c>AttendanceSeeder:RuntimeEnabled</c>.</summary>
    public bool RuntimeEnabled { get; set; }

    /// <summary>Whether the in-process seeder lease is currently held.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Whether the seeder's target device exists in the database.</summary>
    public bool DevicePresent { get; set; }

    /// <summary>
    /// Highest-priority blocking gate, or <c>null</c> when nothing blocks
    /// a run. One of <c>ConfigurationDisabled</c>, <c>MissingDevice</c>,
    /// <c>ConcurrencyConflict</c>.
    /// </summary>
    public string? BlockReason { get; set; }

    /// <summary>True when <see cref="BlockReason"/> is <c>null</c>.</summary>
    public bool ReadyToRun { get; set; }
}
