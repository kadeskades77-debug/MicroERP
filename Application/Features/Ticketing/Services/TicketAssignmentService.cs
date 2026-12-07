using FluentValidation;
using MicroERP.Application.Common.DTOs;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Ticketing.DTOs;
using MicroERP.Application.Features.Ticketing.Interfaces;
using MicroERP.Application.Features.Ticketing.Mappings;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Ticketing;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Application.Features.Ticketing.Services;

public class TicketAssignmentService : ITicketAssignmentService
{
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly INotificationRecipientResolver _notificationRecipientResolver;
    private readonly ICurrentUserService _currentUser;
    private readonly ITicketVisibilityService _visibilityService;
    private readonly IValidator<AssignTicketDto> _assignTicketValidator;
    private readonly IValidator<UnassignTicketDto> _unassignTicketValidator;

    public TicketAssignmentService(
        IApplicationDbContext context,
        IAuditService auditService,
        INotificationService notificationService,
        INotificationRecipientResolver notificationRecipientResolver,
        ICurrentUserService currentUser,
        ITicketVisibilityService visibilityService,
        IValidator<AssignTicketDto> assignTicketValidator,
        IValidator<UnassignTicketDto> unassignTicketValidator)
    {
        _context = context;
        _auditService = auditService;
        _notificationService = notificationService;
        _notificationRecipientResolver = notificationRecipientResolver;
        _currentUser = currentUser;
        _visibilityService = visibilityService;
        _assignTicketValidator = assignTicketValidator;
        _unassignTicketValidator = unassignTicketValidator;
    }

    // =========================================================
    // Notifications
    // =========================================================

    private async Task NotifyTicketAssignedAsync(
        Ticket ticket,
        bool isReassignment,
        CancellationToken ct)
    {
        try
        {
            var recipientUserId =
                await _notificationRecipientResolver.ResolveTicketRecipientAsync(
                    ticket.AssignedToEmployeeId,
                    ticket.AssignedDepartmentId,
                    ct);

            if (string.IsNullOrWhiteSpace(recipientUserId))
            {
                return;
            }

            var actorUserId = _currentUser.UserId;

            if (!string.IsNullOrWhiteSpace(actorUserId) &&
                recipientUserId == actorUserId)
            {
                return;
            }

            await _notificationService.CreateAsync(
                new CreateNotificationDto
                {
                    RecipientUserId = recipientUserId,
                    Title = isReassignment
                        ? "Ticket Reassigned"
                        : "Ticket Assigned",
                    Message = isReassignment
                        ? $"Ticket {ticket.TicketNumber} has been reassigned to you."
                        : $"Ticket {ticket.TicketNumber} has been assigned to you.",
                    Type = NotificationType.Info,
                    Priority = NotificationPriority.Normal,
                    Module = "Ticket",
                    EntityType = "Ticket",
                    EntityId = ticket.Id
                },
                ct);
        }
        catch
        {
            // Notification failure must not affect the ticket operation.
        }
    }

    // =========================================================
    // Assign Ticket
    // =========================================================

    public async Task<Result<TicketDto>> AssignAsync(
     AssignTicketDto dto,
     CancellationToken ct = default)
    {
        // =========================================================
        // Validate Request
        // =========================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var assignValidation =
            await _assignTicketValidator.ValidateAsync(dto, ct);

        if (!assignValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    assignValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        // =========================================================
        // Get Ticket
        // =========================================================

        var ticket =
            await _context.Tickets
                .FirstOrDefaultAsync(
                    x => x.Id == dto.TicketId,
                    ct);

        if (ticket is null)
        {
            return Result<TicketDto>.Failure(
                "Ticket not found.");
        }

        // =========================================================
        // Record-Level Visibility (D-11)
        // =========================================================

        if (!await _visibilityService.CanViewAsync(ticket, ct))
        {
            return Result<TicketDto>.Failure(
                "Ticket not found.");
        }

        // =========================================================
        // Validate Ticket Status
        // =========================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Closed tickets cannot be assigned.");
        }

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketDto>.Failure(
                "Cancelled tickets cannot be assigned.");
        }

        // =========================================================
        // Get Employee (D-11: optional individual assignee)
        // =========================================================

        Employee? employee = null;

        if (dto.EmployeeId.HasValue)
        {
            employee =
                await _context.Employees
                    .AsNoTracking()
                    .Include(x => x.User)
                    .FirstOrDefaultAsync(
                        x =>
                            x.Id == dto.EmployeeId.Value &&
                            x.IsActive,
                        ct);

            if (employee is null)
            {
                return Result<TicketDto>.Failure(
                    "Employee not found or inactive.");
            }

            // =========================================================
            // Same-Department Validation (D-11)
            // =========================================================
            // The individual assignee must belong to the responsible
            // department. No silent cross-department assignment.

            if (dto.DepartmentId.HasValue &&
                employee.DepartmentId != dto.DepartmentId.Value)
            {
                return Result<TicketDto>.Failure(
                    "The selected employee does not belong to the selected department.");
            }
        }

        // =========================================================
        // Resolve Responsible Department (D-11)
        // =========================================================
        // Department comes from the explicit selection or, when only
        // an employee is supplied, is derived from that employee.

        var resolvedDepartmentId =
            employee?.DepartmentId ?? dto.DepartmentId;

        string? resolvedDepartmentName = null;

        if (dto.DepartmentId.HasValue)
        {
            var departmentExists =
                await _context.Departments
                    .AsNoTracking()
                    .AnyAsync(
                        x =>
                            x.Id == dto.DepartmentId.Value &&
                            x.IsActive,
                        ct);

            if (!departmentExists)
            {
                return Result<TicketDto>.Failure(
                    "Department not found or inactive.");
            }

            resolvedDepartmentName =
                await _context.Departments
                    .AsNoTracking()
                    .Where(
                        x =>
                            x.Id == dto.DepartmentId.Value)
                    .Select(
                        x =>
                            x.NameEn)
                    .FirstOrDefaultAsync(ct);
        }

        // =========================================================
        // Get Current Assignment
        // =========================================================

        var currentAssignment =
            await _context.TicketAssignments
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .FirstOrDefaultAsync(
                    x =>
                        x.TicketId == ticket.Id &&
                        x.IsCurrent,
                    ct);

        // =========================================================
        // Prevent Duplicate Assignment
        // =========================================================

        if (employee is not null &&
            currentAssignment is not null &&
            currentAssignment.EmployeeId == employee.Id)
        {
            return Result<TicketDto>.Failure(
                "Ticket is already assigned to this employee.");
        }

        // =========================================================
        // Prevent No-Op Department Routing (D-11)
        // =========================================================

        if (employee is null &&
            ticket.AssignedDepartmentId == resolvedDepartmentId &&
            !ticket.AssignedToEmployeeId.HasValue)
        {
            return Result<TicketDto>.Failure(
                "Ticket is already routed to this department.");
        }

        // =========================================================
        // Store Old Values
        // =========================================================

        var oldValues = new
        {
            AssignedToEmployeeId =
                ticket.AssignedToEmployeeId,

            AssignedDepartmentId =
                ticket.AssignedDepartmentId,

            Status =
                ticket.Status.ToString()
        };

        var oldEmployeeName =
            currentAssignment?
                .Employee?
                .User?
                .FullName;

        var newLabel =
            employee is not null
                ? employee.User?.FullName
                : resolvedDepartmentName;

        // =========================================================
        // Close Previous Assignment
        // =========================================================

        if (currentAssignment is not null)
        {
            currentAssignment.IsCurrent = false;
            currentAssignment.UnassignedOn =
                DateTime.UtcNow;
        }

        // =========================================================
        // Create New Assignment (D-11: individual assignee only)
        // =========================================================
        // A department-only route carries no individual assignee, so
        // no TicketAssignment row is created (EmployeeId is a required
        // FK); the routing is recorded in ticket history and audit.

        TicketAssignment? assignment = null;

        if (employee is not null)
        {
            assignment =
                new TicketAssignment
                {
                    TicketId = ticket.Id,

                    EmployeeId = employee.Id,

                    DepartmentId =
                        employee.DepartmentId,

                    IsCurrent = true
                };

            await _context.TicketAssignments.AddAsync(
                assignment,
                ct);
        }

        // =========================================================
        // Update Ticket
        // =========================================================

        ticket.AssignedToEmployeeId =
            employee?.Id;

        ticket.AssignedDepartmentId =
            resolvedDepartmentId;

        ticket.Status =
            TicketStatus.Assigned;

        // =========================================================
        // Create History
        // =========================================================

        await CreateHistoryAsync(
            ticket.Id,
            TicketHistoryAction.Assigned,
            oldEmployeeName,
            newLabel,
            dto.Notes,
            ct);

        // =========================================================
        // Save Changes
        // =========================================================

        await _context.SaveChangesAsync(ct);

        // =========================================================
        // Notification - T2 Ticket Assigned / Reassigned
        // =========================================================

        await NotifyTicketAssignedAsync(
            ticket,
            isReassignment: currentAssignment is not null,
            ct);

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            oldValues,
            new
            {
                AssignedToEmployeeId =
                    ticket.AssignedToEmployeeId,

                AssignedDepartmentId =
                    ticket.AssignedDepartmentId,

                Status =
                    ticket.Status.ToString(),

                AssignmentId =
                    assignment?.Id,

                EmployeeId =
                    employee?.Id
            },
            ct);

        // =========================================================
        // Get Updated Ticket
        // =========================================================

        var result =
            await _context.Tickets
                .AsNoTracking()
                .Where(x => x.Id == ticket.Id)
                .Select(x => new TicketDto
                {
                    Id = x.Id,

                    TicketNumber =
                        x.TicketNumber,

                    Title =
                        x.Title,

                    Description =
                        x.Description,

                    Status =
                        x.Status,

                    Priority =
                        x.Priority,

                    CategoryId =
                        x.CategoryId,

                    CategoryName =
                        x.Category != null
                            ? x.Category.Name
                            : string.Empty,

                    AssignedToEmployeeId =
                        x.AssignedToEmployeeId,

                    AssignedToEmployeeName =
                        x.AssignedToEmployee != null
                            ? x.AssignedToEmployee.User.FullName
                            : null,

                    AssignedDepartmentId =
                        x.AssignedDepartmentId,

                    AssignedDepartmentName =
                        x.AssignedDepartment != null
                            ? x.AssignedDepartment.NameEn
                            : null,

                    DueOn =
                        x.DueOn,

                    ResolvedOn =
                        x.ResolvedOn,

                    ClosedOn =
                        x.ClosedOn,

                    CreatedOn =
                        x.CreatedOn
                })
                .FirstAsync(ct);

        // =========================================================
        // Return
        // =========================================================

        return Result<TicketDto>.Succeeded(
            result,
            "Ticket assigned successfully.");
    }

    // =========================================================
    // Unassign Ticket
    // =========================================================

    public async Task<Result<TicketDto>> UnassignAsync(
       UnassignTicketDto dto,
       CancellationToken ct = default)
    {
        // =====================================================
        // Validate Request
        // =====================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var unassignValidation =
            await _unassignTicketValidator.ValidateAsync(dto, ct);

        if (!unassignValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    unassignValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        // =====================================================
        // Get Ticket
        // =====================================================

        var ticket =
            await _context.Tickets
                .FirstOrDefaultAsync(
                    x => x.Id == dto.TicketId,
                    ct);

        if (ticket is null)
        {
            return Result<TicketDto>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11)
        // =====================================================

        if (!await _visibilityService.CanViewAsync(ticket, ct))
        {
            return Result<TicketDto>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Validate Ticket Status
        // =====================================================

        // Terminal states are rejected explicitly and before any
        // mutation: unassign must never reopen a Closed or Cancelled
        // ticket (unassign returns an Assigned ticket to Open).

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Closed tickets cannot be unassigned.");
        }

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketDto>.Failure(
                "Cancelled tickets cannot be unassigned.");
        }

        // Only Assigned may be unassigned: unassign's defined outcome is
        // Assigned -> Open, which is not a valid transition from any
        // other state, so no other state may reach the status change.
        if (ticket.Status != TicketStatus.Assigned)
        {
            return Result<TicketDto>.Failure(
                "Only assigned tickets can be unassigned.");
        }

        // =====================================================
        // Get Current Assignment
        // =====================================================
        // D-11 M1: department-only routing carries no TicketAssignment
        // row (EmployeeId is a required FK). Such tickets have no
        // current assignment row but do carry a responsible
        // department; unassign returns them to the triage queue by
        // clearing the department routing. Tickets with neither an
        // assignment row nor a department keep the original failure.

        var assignment =
            await _context.TicketAssignments
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .FirstOrDefaultAsync(
                    x =>
                        x.TicketId == ticket.Id &&
                        x.IsCurrent,
                    ct);

        string? oldEmployeeName;

        if (assignment is not null)
        {
            oldEmployeeName =
                assignment.Employee?.User?.FullName;
        }
        else if (ticket.AssignedDepartmentId.HasValue)
        {
            // History label for a department-only route is the
            // department name (same label convention as AssignAsync).
            oldEmployeeName =
                await _context.Departments
                    .AsNoTracking()
                    .Where(
                        x =>
                            x.Id == ticket.AssignedDepartmentId.Value)
                    .Select(
                        x =>
                            x.NameEn)
                    .FirstOrDefaultAsync(ct);
        }
        else
        {
            return Result<TicketDto>.Failure(
                "Ticket has no current assignment.");
        }

        // =====================================================
        // Old Values
        // =====================================================

        var oldEmployeeId =
            ticket.AssignedToEmployeeId;

        var oldDepartmentId =
            ticket.AssignedDepartmentId;

        // =====================================================
        // Unassign
        // =====================================================

        if (assignment is not null)
        {
            assignment.IsCurrent = false;
            assignment.UnassignedOn = DateTime.UtcNow;
        }

        ticket.AssignedToEmployeeId = null;
        ticket.AssignedDepartmentId = null;

        ticket.Status = TicketStatus.Open;

        // =====================================================
        // Create History
        // =====================================================

        await CreateHistoryAsync(
          ticket.Id,
          TicketHistoryAction.Unassigned,
          oldEmployeeName,
          null,
          dto.Notes,
          ct);

        // =====================================================
        // Save
        // =====================================================

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            new
            {
                AssignedToEmployeeId = oldEmployeeId,
                AssignedDepartmentId = oldDepartmentId,
                Status = TicketStatus.Assigned.ToString()
            },
            new
            {
                AssignedToEmployeeId = (int?)null,
                AssignedDepartmentId = (int?)null,
                Status = TicketStatus.Open.ToString(),
                Notes = dto.Notes
            },
            ct);

       

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketDto>.Succeeded(
            ticket.ToDto(),
            "Ticket unassigned successfully.");
    }

    // =========================================================
    // Get Assignment History
    // =========================================================

    public async Task<Result<List<TicketAssignmentDto>>>
        GetHistoryAsync(
            int ticketId,
            CancellationToken ct = default)
    {
        // =====================================================
        // Validate
        // =====================================================

        if (ticketId <= 0)
        {
            return Result<List<TicketAssignmentDto>>.Failure(
                "Invalid ticket ID.");
        }

        // =====================================================
        // Check Ticket
        // =====================================================

        var ticketExists =
            await _context.Tickets
                .AsNoTracking()
                .AnyAsync(
                    x => x.Id == ticketId,
                    ct);

        if (!ticketExists)
        {
            return Result<List<TicketAssignmentDto>>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11)
        // =====================================================

        if (!await _visibilityService.CanViewAsync(ticketId, ct))
        {
            return Result<List<TicketAssignmentDto>>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Get History
        // =====================================================

        var history =
            await _context.TicketAssignments
                .AsNoTracking()
                .Where(
                    x =>
                        x.TicketId == ticketId)
                .OrderByDescending(
                    x => x.CreatedOn)
                .Select(
                    x => new TicketAssignmentDto
                    {
                        Id =
                            x.Id,

                        TicketId =
                            x.TicketId,

                        EmployeeId =
                            x.EmployeeId,

                        EmployeeName =
                            x.Employee.User.FullName,

                        DepartmentId =
                            x.DepartmentId,

                        DepartmentName =
                            x.Department != null
                                ? x.Department.NameEn
                                : null,

                        IsCurrent =
                            x.IsCurrent,

                        CreatedOn =
                            x.CreatedOn,

                        UnassignedOn =
                            x.UnassignedOn
                    })
                .ToListAsync(ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<List<TicketAssignmentDto>>.Succeeded(
            history);
    }

    // =========================================================
    // Department Employee Lookup (D-11)
    // =========================================================
    // Minimal active-employee lookup scoped to one department, used
    // by the triage/routing workflow to pick an optional individual
    // assignee. Deliberately narrower than the global employee
    // lookup (which requires the HR Employee.View permission and
    // returns no department information).

    public async Task<Result<List<LookupDto>>> GetDepartmentEmployeeLookupAsync(
        int departmentId,
        CancellationToken ct = default)
    {
        if (departmentId <= 0)
        {
            return Result<List<LookupDto>>.Failure(
                "Invalid department ID.");
        }

        var employees =
            await _context.Employees
                .AsNoTracking()
                .Where(
                    x =>
                        x.DepartmentId == departmentId &&
                        x.IsActive)
                .OrderBy(
                    x =>
                        x.User.FullName)
                .Select(
                    x =>
                        new LookupDto
                        {
                            Value = x.Id.ToString(),

                            Text = x.User.FullName
                        })
                .ToListAsync(ct);

        return Result<List<LookupDto>>.Succeeded(employees);
    }

    // =========================================================
    // Department Lookup (D-11)
    // =========================================================
    // Minimal active-department lookup used by the triage/routing
    // workflow. Mirrors the department-scoped employee lookup above:
    // the HR department lookup requires HRPermissions.Department.View,
    // which triage users may not hold.

    public async Task<Result<List<LookupDto>>> GetDepartmentLookupAsync(
        CancellationToken ct = default)
    {
        var departments =
            await _context.Departments
                .AsNoTracking()
                .Where(
                    x =>
                        x.IsActive)
                .OrderBy(
                    x =>
                        x.NameEn)
                .Select(
                    x =>
                        new LookupDto
                        {
                            Value = x.Id.ToString(),

                            Text = x.NameEn,

                            NameAr = x.NameAr,

                            NameEn = x.NameEn
                        })
                .ToListAsync(ct);

        return Result<List<LookupDto>>.Succeeded(departments);
    }

    private async Task CreateHistoryAsync(
    int ticketId,
    TicketHistoryAction action,
    string? oldValue = null,
    string? newValue = null,
    string? notes = null,
    CancellationToken ct = default)
    {
        // =====================================================
        // Create History
        // =====================================================

        var history = new TicketHistory
        {
            TicketId = ticketId,
            Action = action,
            OldValue = BoundHistoryValue(oldValue),
            NewValue = BoundHistoryValue(newValue),
            Notes = BoundHistoryValue(notes)
        };

        // =====================================================
        // Add History
        // =====================================================

        await _context.TicketHistories.AddAsync(
            history,
            ct);
    }

    // TicketHistory OldValue/NewValue/Notes are limited to 2000 characters
    // at the persistence layer (employee FullName is stored as nvarchar(max)
    // and is otherwise unbounded). Bounded representation keeps writes from
    // failing at SaveChanges.
    private static string? BoundHistoryValue(string? value)
    {
        if (value is null || value.Length <= 2000)
            return value;

        return value[..1997] + "...";
    }

    // =========================================================
    // Audit (best effort)
    // =========================================================

    // The business operation is already committed before audit is written,
    // so an audit write failure must not turn a successful operation into
    // an error response (same best-effort pattern as NotifyTicketAssignedAsync).
    private async Task TryLogAuditAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken ct = default)
    {
        try
        {
            await _auditService.LogAsync(
                action,
                entityName,
                entityId,
                oldValues,
                newValues,
                ct);
        }
        catch
        {
            // Audit failure must not affect the ticket operation.
        }
    }



}

