namespace MicroERP.Application.Features.Ticketing.DTOs;

public class AssignTicketDto
{
    public int TicketId { get; set; }

    // =========================================================
    // D-11 routing
    // =========================================================
    // DepartmentId: the responsible department (triage routing).
    // EmployeeId: optional individual assignee within that
    // department. At least one of DepartmentId / EmployeeId is
    // required; when only EmployeeId is supplied the responsible
    // department is derived from the employee.
    public int? DepartmentId { get; set; }

    public int? EmployeeId { get; set; }

    public string? Notes { get; set; }
}
