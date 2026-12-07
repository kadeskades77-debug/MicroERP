namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class AttendanceScheduleLookupDto
{
    public int WorkScheduleId { get; set; }


    public string Name { get; set; } = null!;


    public TimeOnly FirstShiftStart { get; set; }

    public TimeOnly FirstShiftEnd { get; set; }


    public TimeOnly? SecondShiftStart { get; set; }

    public TimeOnly? SecondShiftEnd { get; set; }
}
