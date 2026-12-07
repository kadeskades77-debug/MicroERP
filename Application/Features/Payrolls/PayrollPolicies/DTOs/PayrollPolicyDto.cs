using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.PayrollPolicies.DTOs;

public class PayrollPolicyDto
{
    public int Id { get; set; }


    public string Name { get; set; } = null!;


    public int WorkingDays { get; set; }


    public int WorkingMinutesPerDay { get; set; }


    public int MonthlyFreeMinutes { get; set; }


    public decimal AbsentDeductionFactor { get; set; }


    public bool EnablePartialAttendanceDeduction { get; set; }


    public PartialAttendanceCalculationType PartialAttendanceCalculationType { get; set; }


    public int PartialAttendanceCalculationTypeId { get; set; }


    public string PartialAttendanceCalculationTypeName { get; set; } = null!;


    public decimal PartialAttendanceWithPermissionPercentage { get; set; }


    public decimal PartialAttendanceWithoutPermissionPercentage { get; set; }


    public decimal PartialAttendanceWithPermissionDeductionFactor { get; set; }


    public decimal PartialAttendanceWithoutPermissionDeductionFactor { get; set; }


    public bool IsDefault { get; set; }


    public bool IsActive { get; set; }
}
