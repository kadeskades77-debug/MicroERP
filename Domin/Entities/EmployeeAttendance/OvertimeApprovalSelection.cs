using MicroERP.Domin.Common;

namespace MicroERP.Domin.Entities.EmployeeAttendance;

/// <summary>
/// Server-authoritative snapshot of the Pending overtime IDs that matched
/// the approver's filters when Select All was requested. The opaque token is
/// bound to the creating user and is single-use until it expires.
/// </summary>
public class OvertimeApprovalSelection : BaseEntity
{
    public string Token { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }

    public int EligibleCount { get; set; }

    /// <summary>
    /// Exact Pending overtime IDs captured at selection time. Persisted as a
    /// JSON array so exclusion is resolved server-side without trusting
    /// client-supplied IDs or timestamps.
    /// </summary>
    public List<int> EmployeeOvertimeIds { get; set; } = new();

    /// <summary>
    /// Optional traceability copy of the filter used to create the snapshot.
    /// It is never used for execution.
    /// </summary>
    public string? FilterJson { get; set; }
}
