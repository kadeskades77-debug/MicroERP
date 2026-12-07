namespace MicroERP.Application.Features.Ticketing.DTOs;

public class TicketFilterDto
{
    public string? Search { get; set; }
    public int? Status { get; set; }
    public int? Priority { get; set; }
    public int? CategoryId { get; set; }
    public int? AssignedToEmployeeId { get; set; }
    public int? AssignedDepartmentId { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }

    // =========================================================
    // D-11 record-level filters
    // =========================================================
    // AwaitingTriage: only tickets with no responsible department and
    // no individual assignee (the triage queue).
    public bool? AwaitingTriage { get; set; }

    // MyDepartment: server-resolved to the caller's own employee
    // department; clients cannot target another department with it.
    public bool? MyDepartment { get; set; }

    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
