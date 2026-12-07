namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;

public class UpdateOvertimePolicyDto
{
    public string? Name { get; set; }


    public decimal? NormalMultiplier { get; set; }


    public decimal? WeekendMultiplier { get; set; }


    public int? MinimumWeekendHolidayWorkMinutes { get; set; }


    public decimal? HolidayMultiplier { get; set; }


    public int? WorkingHoursPerDay { get; set; }


    public int? MaxHoursPerDay { get; set; }


    public int? MinimumNormalOvertimeMinutes { get; set; }


    public bool? RequireApproval { get; set; }


    public bool? IsDefault { get; set; }


    public bool? IsActive { get; set; }
}
