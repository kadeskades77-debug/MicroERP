namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class EmployeeAttendanceDeviceDto
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public int AttendanceDeviceId { get; set; }

    public string DeviceName { get; set; } = null!;

    public string DeviceEmployeeId { get; set; } = null!;
}
