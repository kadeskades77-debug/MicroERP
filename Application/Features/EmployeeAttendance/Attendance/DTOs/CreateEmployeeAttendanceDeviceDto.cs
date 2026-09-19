namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class CreateEmployeeAttendanceDeviceDto
{
    public int EmployeeId { get; set; }

    public int AttendanceDeviceId { get; set; }

    public string DeviceEmployeeId { get; set; } = null!;
}
