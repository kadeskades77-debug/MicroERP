using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;
using MicroERP.Domin.Entities.Policies;

namespace MicroERP.Application.Common.Mappings;

public static class OvertimePolicyMappings
{
    public static OvertimePolicyDto ToDto(
        this OvertimePolicy policy)
    {
        return new OvertimePolicyDto
        {
            Id = policy.Id,

            Name = policy.Name,

            NormalMultiplier = policy.NormalMultiplier,

            WeekendMultiplier = policy.WeekendMultiplier,

            MinimumWeekendHolidayWorkMinutes =
                policy.MinimumWeekendHolidayWorkMinutes,

            HolidayMultiplier = policy.HolidayMultiplier,

            WorkingHoursPerDay = policy.WorkingHoursPerDay,

            MaxHoursPerDay = policy.MaxHoursPerDay,

            MinimumNormalOvertimeMinutes =
                policy.MinimumNormalOvertimeMinutes,

            RequireApproval = policy.RequireApproval,

            IsActive = policy.IsActive,

            IsDefault = policy.IsDefault
        };
    }
}
