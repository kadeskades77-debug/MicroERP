using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime
{
    public class OvertimeReportDto
    {
        public int Id { get; set; }

        public int EmployeeId { get; set; }

        public string EmployeeName { get; set; } = null!;

        public string? Department { get; set; } = null!;

        // Paired name convention (same as LookupDto / DepartmentDto): the API
        // returns both languages and the client selects, so no server-side
        // culture/header mechanism is introduced for one field.
        public string? DepartmentAr { get; set; }

        public DateTime StartDateTime { get; set; }

        public DateTime EndDateTime { get; set; }

        public int TotalMinutes { get; set; }

        public decimal TotalHours { get; set; }

        public decimal HourlyRate { get; set; }

        public decimal Multiplier { get; set; }

        public decimal Amount { get; set; }

        public OvertimeType Type { get; set; }

        public OvertimeStatus Status { get; set; }

        public OvertimeSource Source { get; set; }

        public string? Reason { get; set; }

        public bool IsPaid { get; set; }
    }
}
