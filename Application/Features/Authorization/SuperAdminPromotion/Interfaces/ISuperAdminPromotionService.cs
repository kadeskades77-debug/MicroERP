using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.DTOs;

namespace MicroERP.Application.Features.Authorization.SuperAdminPromotion.Interfaces;

// SuperAdmin portal operations. Authorization is enforced by the
// controller policies (SuperAdminPortalAccess + the exact capability
// permission per mutation); the service enforces the domain rules
// (N1 no self-promotion, A4 self-grant allowed, last-manager guard).
public interface ISuperAdminPromotionService
{
    Task<Result<List<SuperAdminPromotionUserDto>>> GetUsersAsync(
        CancellationToken cancellationToken = default);

    // Requires SuperAdmin.Promote. N1: the target must not be the
    // acting user.
    Task<Result> PromoteToSuperAdminAsync(
        string targetUserId,
        CancellationToken cancellationToken = default);

    // Requires SuperAdmin.ManagePromoters. A4: self-grant is allowed
    // and audited.
    Task<Result> GrantPromoterAsync(
        string targetUserId,
        CancellationToken cancellationToken = default);

    Task<Result> RevokePromoterAsync(
        string targetUserId,
        CancellationToken cancellationToken = default);

    // Requires SuperAdmin.ManagePromoters.
    Task<Result> GrantPromotionManagerAsync(
        string targetUserId,
        CancellationToken cancellationToken = default);

    // Last-holder guard: revoking the final ManagePromoters holder is
    // rejected inside the mutation transaction.
    Task<Result> RevokePromotionManagerAsync(
        string targetUserId,
        CancellationToken cancellationToken = default);
}
