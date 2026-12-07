using MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;
using MicroERP.Domin.Entities.Policies;

namespace MicroERP.Application.Common.Mappings;

public static class PayrollPolicyMappings
{
    public static PayrollPolicyDto ToDto(
        this PayrollPolicy policy)
    {
        return new PayrollPolicyDto
        {
            Id = policy.Id,

            Name = policy.Name,

            WorkingDays = policy.WorkingDays,

            WorkingMinutesPerDay = policy.WorkingMinutesPerDay,

            MonthlyFreeMinutes = policy.MonthlyFreeMinutes,

            AbsentDeductionFactor = policy.AbsentDeductionFactor,

            EnablePartialAttendanceDeduction = policy.EnablePartialAttendanceDeduction,

            PartialAttendanceCalculationType = policy.PartialAttendanceCalculationType,

            PartialAttendanceCalculationTypeId = (int)policy.PartialAttendanceCalculationType,

            PartialAttendanceCalculationTypeName = policy.PartialAttendanceCalculationType.ToString(),

            PartialAttendanceWithPermissionPercentage = policy.PartialAttendanceWithPermissionPercentage,

            PartialAttendanceWithoutPermissionPercentage = policy.PartialAttendanceWithoutPermissionPercentage,

            PartialAttendanceWithPermissionDeductionFactor = policy.PartialAttendanceWithPermissionDeductionFactor,

            PartialAttendanceWithoutPermissionDeductionFactor = policy.PartialAttendanceWithoutPermissionDeductionFactor,

            IsDefault = policy.IsDefault,

            IsActive = policy.IsActive
        };
    }
}
