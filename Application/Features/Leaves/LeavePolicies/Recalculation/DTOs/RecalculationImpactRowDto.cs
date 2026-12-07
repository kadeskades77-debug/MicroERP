namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

public class RecalculationImpactRowDto
{
    public int EmployeeId { get; set; }


    public string EmployeeName { get; set; } = null!;


    public int Year { get; set; }


    public bool HasBalanceRow { get; set; }


    public int? CurrentTotalDays { get; set; }


    public int? UsedDays { get; set; }


    public int? CurrentRemainingDays { get; set; }


    public int NewEntitlement { get; set; }


    public int? NewTotalDays { get; set; }


    public int? NewRemainingDays { get; set; }


    public string ChangeType { get; set; } = null!;
}
