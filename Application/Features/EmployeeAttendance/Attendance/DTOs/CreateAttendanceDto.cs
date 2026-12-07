using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class CreateAttendanceDto
{
    public int EmployeeId { get; set; }


    public DateOnly Date { get; set; }


    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;


    public TimeOnly? FirstShiftCheckIn { get; set; }


    public TimeOnly? FirstShiftCheckOut { get; set; }


    public TimeOnly? SecondShiftCheckIn { get; set; }


    public TimeOnly? SecondShiftCheckOut { get; set; }


    public string? Notes { get; set; }
}
