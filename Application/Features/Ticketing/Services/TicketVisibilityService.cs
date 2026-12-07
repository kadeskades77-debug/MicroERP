using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Ticketing.Interfaces;
using MicroERP.Domin.Entities.Ticketing;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Ticketing.Services;

// =========================================================
// Record-Level Ticket Visibility (D-11)
// =========================================================
// Visibility rules (approved):
//   1. Ticket.ViewAll  -> sees every ticket, unconditionally.
//   2. Creator         -> CreatedBy == current user id.
//   3. Department      -> ticket's responsible department == caller's
//                         employee department.
//   4. Assignee        -> ticket's individual assignee == caller's
//                         employee id.
//   5. Triage queue    -> holders of Ticket.Assign additionally see
//                         tickets that have no responsible department
//                         yet (awaiting triage).
// A ticket with no responsible department is visible only to its
// creator, triage-authorized users, and Ticket.ViewAll holders.
public class TicketVisibilityService : ITicketVisibilityService
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuthorizationManager _authorizationManager;

    private bool _resolved;
    private int? _employeeId;
    private int? _departmentId;
    private bool _hasViewAll;
    private bool _hasTriage;

    public TicketVisibilityService(
        IApplicationDbContext context,
        ICurrentUserService currentUser,
        IAuthorizationManager authorizationManager)
    {
        _context = context;
        _currentUser = currentUser;
        _authorizationManager = authorizationManager;
    }

    // =========================================================
    // Caller Context
    // =========================================================

    private async Task EnsureResolvedAsync(CancellationToken ct)
    {
        if (_resolved)
        {
            return;
        }

        var userId =
            _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            _resolved = true;
            return;
        }

        var employee =
            await _context.Employees
                .AsNoTracking()
                .Where(
                    x =>
                        x.UserId == userId &&
                        x.IsActive)
                .Select(
                    x =>
                        new
                        {
                            x.Id,
                            x.DepartmentId
                        })
                .FirstOrDefaultAsync(ct);

        _employeeId =
            employee?.Id;

        _departmentId =
            employee?.DepartmentId;

        var permissions =
            await _authorizationManager
                .GetPermissionsByUserAsync(userId);

        _hasViewAll =
            permissions.Contains(
                TicketPermissions.Ticket.ViewAll,
                StringComparer.OrdinalIgnoreCase);

        _hasTriage =
            permissions.Contains(
                TicketPermissions.Ticket.Assign,
                StringComparer.OrdinalIgnoreCase);

        _resolved = true;
    }

    public async Task<int?> GetCallerEmployeeIdAsync(
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        return _employeeId;
    }

    public async Task<int?> GetCallerDepartmentIdAsync(
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        return _departmentId;
    }

    public async Task<bool> HasViewAllAsync(
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        return _hasViewAll;
    }

    // =========================================================
    // Single-Ticket Checks
    // =========================================================

    public async Task<bool> CanViewAsync(
        Ticket ticket,
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        if (ticket is null)
        {
            return false;
        }

        if (_hasViewAll)
        {
            return true;
        }

        var userId =
            _currentUser.UserId;

        if (!string.IsNullOrWhiteSpace(userId) &&
            ticket.CreatedBy == userId)
        {
            return true;
        }

        if (_departmentId.HasValue &&
            ticket.AssignedDepartmentId == _departmentId.Value)
        {
            return true;
        }

        if (_employeeId.HasValue &&
            ticket.AssignedToEmployeeId == _employeeId.Value)
        {
            return true;
        }

        if (_hasTriage &&
            ticket.AssignedDepartmentId is null)
        {
            return true;
        }

        return false;
    }

    public async Task<bool> CanViewAsync(
        int ticketId,
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        if (_hasViewAll)
        {
            return true;
        }

        if (ticketId <= 0)
        {
            return false;
        }

        var ticket =
            await _context.Tickets
                .AsNoTracking()
                .Where(
                    x =>
                        x.Id == ticketId)
                .Select(
                    x =>
                        new
                        {
                            x.CreatedBy,
                            x.AssignedDepartmentId,
                            x.AssignedToEmployeeId
                        })
                .FirstOrDefaultAsync(ct);

        if (ticket is null)
        {
            return false;
        }

        var userId =
            _currentUser.UserId;

        if (!string.IsNullOrWhiteSpace(userId) &&
            ticket.CreatedBy == userId)
        {
            return true;
        }

        if (_departmentId.HasValue &&
            ticket.AssignedDepartmentId == _departmentId.Value)
        {
            return true;
        }

        if (_employeeId.HasValue &&
            ticket.AssignedToEmployeeId == _employeeId.Value)
        {
            return true;
        }

        if (_hasTriage &&
            ticket.AssignedDepartmentId is null)
        {
            return true;
        }

        return false;
    }

    // =========================================================
    // Query Scoping
    // =========================================================

    public async Task<IQueryable<Ticket>> ApplyViewScopeAsync(
        IQueryable<Ticket> query,
        CancellationToken ct = default)
    {
        await EnsureResolvedAsync(ct);

        if (_hasViewAll)
        {
            return query;
        }

        var userId =
            string.IsNullOrWhiteSpace(_currentUser.UserId)
                ? null
                : _currentUser.UserId;

        var employeeId =
            _employeeId;

        var departmentId =
            _departmentId;

        var hasTriage =
            _hasTriage;

        return query.Where(
            x =>
                (userId != null && x.CreatedBy == userId) ||
                (departmentId.HasValue &&
                    x.AssignedDepartmentId == departmentId.Value) ||
                (employeeId.HasValue &&
                    x.AssignedToEmployeeId == employeeId.Value) ||
                (hasTriage &&
                    x.AssignedDepartmentId == null));
    }
}
