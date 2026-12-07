namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;

public class BulkApproveCarryForwardDto
{
    public ApproveCarryForwardItemDto[] Items { get; set; } =
        Array.Empty<ApproveCarryForwardItemDto>();
}
