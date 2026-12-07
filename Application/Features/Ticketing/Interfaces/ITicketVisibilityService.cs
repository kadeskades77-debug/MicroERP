using MicroERP.Domin.Entities.Ticketing;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Ticketing.Interfaces;

// =========================================================
// Record-Level Ticket Visibility (D-11)
// =========================================================
// Central authority for "may the current caller see this ticket?".
// All ticket read/write paths and all child-resource paths must go
// through this service instead of re-implementing the predicate.
public interface ITicketVisibilityService
{
    // =========================================================
    // Resolved caller context
    // =========================================================
    // Null when the authenticated user has no employee record.
    Task<int?> GetCallerEmployeeIdAsync(CancellationToken ct = default);

    Task<int?> GetCallerDepartmentIdAsync(CancellationToken ct = default);

    Task<bool> HasViewAllAsync(CancellationToken ct = default);

    // =========================================================
    // Single-ticket checks
    // =========================================================
    Task<bool> CanViewAsync(Ticket ticket, CancellationToken ct = default);

    Task<bool> CanViewAsync(int ticketId, CancellationToken ct = default);

    // =========================================================
    // Query scoping
    // =========================================================
    // Applies the record-level visibility predicate to a ticket query.
    // Must be applied before pagination, counting, or projection.
    Task<IQueryable<Ticket>> ApplyViewScopeAsync(
        IQueryable<Ticket> query,
        CancellationToken ct = default);
}
