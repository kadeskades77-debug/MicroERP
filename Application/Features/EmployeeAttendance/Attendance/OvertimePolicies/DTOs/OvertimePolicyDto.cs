namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;

public class OvertimePolicyDto
{
    public int Id { get; set; }


    public string Name { get; set; } = string.Empty;


    public decimal NormalMultiplier { get; set; }


    public decimal WeekendMultiplier { get; set; }


    public int MinimumWeekendHolidayWorkMinutes { get; set; }


    public decimal HolidayMultiplier { get; set; }


    public int WorkingHoursPerDay { get; set; }


    public int MaxHoursPerDay { get; set; }


    public int MinimumNormalOvertimeMinutes { get; set; }


    public bool RequireApproval { get; set; }


    public bool IsActive { get; set; }


    public bool IsDefault { get; set; }
}
