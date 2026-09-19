namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class AttendanceDeviceLookupDto
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string DeviceCode { get; set; } = null!;

    public bool IsActiveDevice { get; set; }
}
