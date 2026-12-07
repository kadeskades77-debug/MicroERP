namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

public class RecalculationApplyDto
{
    public string PreviewToken { get; set; } = string.Empty;


    public bool ConfirmApply { get; set; }
}
