using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.DTOs;

public class UpdateLeavePolicyDto
{
    public decimal? DaysPerMonth { get; set; }


    public int? MaximumDaysPerYear { get; set; }


    public bool? AllowNegativeBalance { get; set; }


    public int? MaxNegativeDays { get; set; }


    public bool? RequiresBalance { get; set; }
}
