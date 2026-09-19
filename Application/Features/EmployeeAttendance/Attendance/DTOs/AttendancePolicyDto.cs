namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs;

public class AttendancePolicyDto
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;


    public int AbsentPenaltyPoints { get; set; }


    public int PartialAttendancePenaltyPoints { get; set; }


    public decimal UnpaidLeavePenaltyPoints { get; set; }


    public int MonthlyAnnualLeaveLimit { get; set; }


    public int AnnualLeavePenaltyPoints { get; set; }


    public int MonthlySickLeaveLimit { get; set; }


    public int SickLeavePenaltyPoints { get; set; }


    public int MissingCheckInPenaltyPoints { get; set; }


    public int MissingCheckOutPenaltyPoints { get; set; }


    public int LateGraceMinutes { get; set; }


    public int LateMinutesPerPenaltyPoint { get; set; }


    public int LostTimeGraceMinutes { get; set; }


    public int LostMinutesPerPenaltyPoint { get; set; }


    public int MonthlyEarlyLeaveLimit { get; set; }


    public int EarlyLeavePenaltyPoints { get; set; }


    public int MinimumWorkMinutes { get; set; }


    public int MinimumPerformanceScore { get; set; }


    public int MaximumPerformanceScore { get; set; }


    public bool IsDefault { get; set; }
}
