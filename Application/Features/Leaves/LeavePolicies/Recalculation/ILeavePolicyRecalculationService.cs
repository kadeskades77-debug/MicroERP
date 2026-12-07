using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation;

public interface ILeavePolicyRecalculationService
{
    Task<Result<RecalculationPreviewDto>> PreviewAsync(
        int policyId,
        CancellationToken cancellationToken = default);


    Task<Result<RecalculationApplyResultDto>> ApplyAsync(
        int policyId,
        RecalculationApplyDto dto,
        CancellationToken cancellationToken = default);
}
