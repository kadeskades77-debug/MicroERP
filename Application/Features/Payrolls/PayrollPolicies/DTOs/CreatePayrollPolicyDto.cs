using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;

public class CreatePayrollPolicyDto
{
    public string Name { get; set; } = null!;


    public int WorkingDays { get; set; }


    public int WorkingMinutesPerDay { get; set; }


    public int MonthlyFreeMinutes { get; set; }


    public decimal AbsentDeductionFactor { get; set; } = 1m;


    public bool EnablePartialAttendanceDeduction { get; set; }


    public PartialAttendanceCalculationType PartialAttendanceCalculationType { get; set; }


    public decimal PartialAttendanceWithPermissionPercentage { get; set; }


    public decimal PartialAttendanceWithoutPermissionPercentage { get; set; }


    public decimal PartialAttendanceWithPermissionDeductionFactor { get; set; }


    public decimal PartialAttendanceWithoutPermissionDeductionFactor { get; set; }


    public bool IsDefault { get; set; }
}
