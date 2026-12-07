using FluentValidation;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Ticketing.DTOs;
using MicroERP.Application.Features.Ticketing.Interfaces;
using MicroERP.Application.Features.Ticketing.Mappings;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Ticketing;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Application.Features.Ticketing.Services;

public class TicketService : ITicketService
{
    private readonly IApplicationDbContext _context;
    private readonly ITicketNumberGenerator _ticketNumberGenerator;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly INotificationRecipientResolver _notificationRecipientResolver;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuthorizationManager _authorizationManager;
    private readonly ITicketVisibilityService _visibilityService;
    private readonly IValidator<CreateTicketDto> _createTicketValidator;
    private readonly IValidator<UpdateTicketDto> _updateTicketValidator;
    private readonly IValidator<ChangeTicketStatusDto> _changeTicketStatusValidator;
    private readonly IValidator<ChangeTicketPriorityDto> _changeTicketPriorityValidator;
    private readonly IValidator<TicketActionDto> _ticketActionValidator;

    public TicketService(
        IApplicationDbContext context,
        ITicketNumberGenerator ticketNumberGenerator,
        IAuditService auditService,
        INotificationService notificationService,
        INotificationRecipientResolver notificationRecipientResolver,
        ICurrentUserService currentUser,
        IAuthorizationManager authorizationManager,
        ITicketVisibilityService visibilityService,
        IValidator<CreateTicketDto> createTicketValidator,
        IValidator<UpdateTicketDto> updateTicketValidator,
        IValidator<ChangeTicketStatusDto> changeTicketStatusValidator,
        IValidator<ChangeTicketPriorityDto> changeTicketPriorityValidator,
        IValidator<TicketActionDto> ticketActionValidator)
    {
        _context = context;
        _ticketNumberGenerator = ticketNumberGenerator;
        _auditService = auditService;
        _notificationService = notificationService;
        _notificationRecipientResolver = notificationRecipientResolver;
        _currentUser = currentUser;
        _authorizationManager = authorizationManager;
        _visibilityService = visibilityService;
        _createTicketValidator = createTicketValidator;
        _updateTicketValidator = updateTicketValidator;
        _changeTicketStatusValidator = changeTicketStatusValidator;
        _changeTicketPriorityValidator = changeTicketPriorityValidator;
        _ticketActionValidator = ticketActionValidator;
    }

    // =========================================================
    // Permission Check
    // =========================================================

    private async Task<bool> UserHasPermissionAsync(
        string permission)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
            return false;

        var userPermissions =
            await _authorizationManager
                .GetPermissionsByUserAsync(userId);

        return userPermissions.Contains(
            permission,
            StringComparer.OrdinalIgnoreCase);
    }

    // =========================================================
    // Notifications
    // =========================================================

    private async Task NotifyTicketAsync(
        Ticket ticket,
        bool includeReporter,
        bool includeAssignee,
        string title,
        string message,
        NotificationType type,
        NotificationPriority priority,
        CancellationToken ct)
    {
        try
        {
            var recipients =
                new HashSet<string>(StringComparer.Ordinal);

            if (includeAssignee)
            {
                var assigneeUserId =
                    await _notificationRecipientResolver.ResolveTicketRecipientAsync(
                        ticket.AssignedToEmployeeId,
                        ticket.AssignedDepartmentId,
                        ct);

                if (!string.IsNullOrWhiteSpace(assigneeUserId))
                {
                    recipients.Add(assigneeUserId);
                }
            }

            if (includeReporter &&
                !string.IsNullOrWhiteSpace(ticket.CreatedBy))
            {
                recipients.Add(ticket.CreatedBy);
            }

            var actorUserId = _currentUser.UserId;

            if (!string.IsNullOrWhiteSpace(actorUserId))
            {
                recipients.Remove(actorUserId);
            }

            foreach (var recipientUserId in recipients)
            {
                try
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId = recipientUserId,
                            Title = title,
                            Message = message,
                            Type = type,
                            Priority = priority,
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
        }
        catch
        {
            // Notification failure must not affect the ticket operation.
        }
    }

    // =========================================================
    // Create
    // =========================================================


public async Task<Result<TicketDto>> CreateAsync(
    CreateTicketDto dto,
    CancellationToken ct = default)
    {
        // =====================================================
        // Validate
        // =====================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var createValidation =
            await _createTicketValidator.ValidateAsync(dto, ct);

        if (!createValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<TicketDto>.Failure(
                "Ticket title is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.Description))
        {
            return Result<TicketDto>.Failure(
                "Ticket description is required.");
        }

        if (dto.CategoryId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Ticket category is required.");
        }

        // =====================================================
        // Category
        // =====================================================

        var userId =
            _currentUser.UserId;

        var categoryInfo =
            await _context.TicketCategories
                .AsNoTracking()
                .Where(
                    x =>
                        x.Id == dto.CategoryId &&
                        x.IsActive)
                .Select(
                    x => new
                    {
                        CreatedByName =
                            _context.Users
                                .Where(u => u.Id == userId)
                                .Select(u => u.FullName)
                                .FirstOrDefault()
                    })
                .FirstOrDefaultAsync(ct);

        if (categoryInfo is null)
        {
            return Result<TicketDto>.Failure(
                "Ticket category not found or inactive.");
        }

        var createdByName =
            categoryInfo.CreatedByName;

        // =====================================================
        // Validate Priority
        // =====================================================

        if (!Enum.IsDefined(dto.Priority))
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket priority.");
        }

        // =====================================================
        // Validate Assignment Permission (D-10)
        // =====================================================

        if (dto.AssignedToEmployeeId.HasValue ||
            dto.AssignedDepartmentId.HasValue)
        {
            var canAssign =
                await UserHasPermissionAsync(
                    TicketPermissions.Ticket.Assign);

            if (!canAssign)
            {
                return Result<TicketDto>.Failure(
                    "Assigning a ticket requires the Ticket.Assign permission.");
            }
        }

        // =====================================================
        // Validate Assigned Employee
        // =====================================================
        // D-11: the employee (when supplied) must be active and,
        // when a responsible department is also supplied, must
        // belong to that department (no silent cross-department
        // assignment). When only an employee is supplied, the
        // responsible department is derived from that employee so
        // a ticket never carries an assignee without a department.

        int? resolvedAssignedDepartmentId =
            dto.AssignedDepartmentId;

        if (dto.AssignedToEmployeeId.HasValue)
        {
            var assignedEmployee =
                await _context.Employees
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x =>
                            x.Id == dto.AssignedToEmployeeId.Value &&
                            x.IsActive,
                        ct);

            if (assignedEmployee is null)
            {
                return Result<TicketDto>.Failure(
                    "Assigned employee not found or inactive.");
            }

            if (dto.AssignedDepartmentId.HasValue &&
                assignedEmployee.DepartmentId != dto.AssignedDepartmentId.Value)
            {
                return Result<TicketDto>.Failure(
                    "Assigned employee does not belong to the selected department.");
            }

            resolvedAssignedDepartmentId =
                assignedEmployee.DepartmentId;
        }

        // =====================================================
        // Generate Ticket Number
        // =====================================================

        var ticketNumber =
            await _ticketNumberGenerator.GenerateAsync(ct);

        // =====================================================
        // Create Ticket
        // =====================================================

        var ticket = new Ticket
        {
            TicketNumber = ticketNumber,

            Title = dto.Title.Trim(),

            Description = dto.Description.Trim(),

            // D-11 M1: any routing — individual assignee or
            // department-only — lands the ticket in Assigned, the
            // existing "routed/owned" status. This unifies
            // creation-time routing with subsequent routing
            // (AssignAsync), which also sets Assigned for both
            // forms. Unrouted tickets remain Open (the triage
            // queue is defined by the absence of a responsible
            // department, not by status).
            Status =
                dto.AssignedToEmployeeId.HasValue ||
                resolvedAssignedDepartmentId.HasValue
                    ? TicketStatus.Assigned
                    : TicketStatus.Open,

            Priority = dto.Priority,

            CategoryId = dto.CategoryId,

            AssignedToEmployeeId =
                dto.AssignedToEmployeeId,

            AssignedDepartmentId =
                resolvedAssignedDepartmentId,

            DueOn = dto.DueOn
        };

        await _context.Tickets.AddAsync(
            ticket,
            ct);

        // =====================================================
        // Assignment Record (D-11)
        // =====================================================
        // A created ticket that already carries an individual
        // assignee gets a current TicketAssignment row so the
        // assignment history and the unassign operation (which
        // requires a current assignment) stay coherent.

        if (ticket.AssignedToEmployeeId.HasValue)
        {
            await _context.TicketAssignments.AddAsync(
                new TicketAssignment
                {
                    TicketId = ticket.Id,

                    EmployeeId =
                        ticket.AssignedToEmployeeId.Value,

                    DepartmentId =
                        ticket.AssignedDepartmentId,

                    IsCurrent = true
                },
                ct);
        }

        // =====================================================
        // Create History
        // =====================================================

        await CreateHistoryAsync(
            ticket,
            TicketHistoryAction.Created,
            null,
            ticket.Status.ToString(),
            "Ticket created.",
            ct);

        // =====================================================
        // Save Ticket + History
        // =====================================================

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Notification - T1 Ticket Created With Assignee
        // =====================================================

        if (ticket.AssignedToEmployeeId.HasValue ||
            ticket.AssignedDepartmentId.HasValue)
        {
            await NotifyTicketAsync(
                ticket,
                includeReporter: false,
                includeAssignee: true,
                title: "Ticket Assigned",
                message:
                    $"Ticket {ticket.TicketNumber} has been assigned to you.",
                type: NotificationType.Info,
                priority: ticket.Priority == TicketPriority.Critical
                    ? NotificationPriority.High
                    : NotificationPriority.Normal,
                ct);
        }

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Create,
            nameof(Ticket),
            ticket.Id.ToString(),
            null,
            new
            {
                ticket.TicketNumber,
                ticket.Title,
                ticket.Description,
                ticket.Status,
                ticket.Priority,
                ticket.CategoryId,
                ticket.AssignedToEmployeeId,
                ticket.AssignedDepartmentId,
                ticket.DueOn
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketDto>.Succeeded(
            ticket.ToDto(createdByName),
            "Ticket created successfully.");
    }




    // =========================================================
    // Get By Id
    // =========================================================

    public async Task<Result<TicketDto>> GetByIdAsync(
     int id,
     CancellationToken ct = default)
    {
        // =====================================================
        // Validate
        // =====================================================

        if (id <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        // =====================================================
        // Get Ticket
        // =====================================================

        var ticket =
            await _context.Tickets
                .AsNoTracking()
                .Include(x => x.Category)
                .Include(x => x.AssignedToEmployee)
                    .ThenInclude(x => x.User)
                .Include(x => x.AssignedDepartment)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        // =====================================================
        // Validate Ticket
        // =====================================================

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
        // Get Creator Name
        // =====================================================

        var createdByName =
            await _context.Users
                .AsNoTracking()
                .Where(
                    x =>
                        x.Id == ticket.CreatedBy)
                .Select(
                    x =>
                        x.FullName)
                .FirstOrDefaultAsync(ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketDto>.Succeeded(
            ticket.ToDto(createdByName),
            "Ticket retrieved successfully.");
    }

    // =========================================================
    // Get All
    // =========================================================


    public async Task<Result<PagedResult<TicketDto>>> GetAllAsync(
    TicketFilterDto filter,
    CancellationToken ct = default)
    {
        // =========================================================
        // Validate Filter
        // =========================================================

        if (filter is null)
        {
            return Result<PagedResult<TicketDto>>.Failure(
                "Filter is required.");
        }

        if (filter.PageNumber < 1)
        {
            return Result<PagedResult<TicketDto>>.Failure(
                "Page number must be greater than zero.");
        }

        if (filter.PageSize < 1)
        {
            return Result<PagedResult<TicketDto>>.Failure(
                "Page size must be greater than zero.");
        }

        if (filter.PageSize > 100)
        {
            return Result<PagedResult<TicketDto>>.Failure(
                "Page size cannot exceed 100.");
        }

        if (filter.FromDate.HasValue &&
            filter.ToDate.HasValue &&
            filter.FromDate.Value > filter.ToDate.Value)
        {
            return Result<PagedResult<TicketDto>>.Failure(
                "From date cannot be greater than To date.");
        }

        // =========================================================
        // Query
        // =========================================================

        var query =
            _context.Tickets
                .AsNoTracking()
                .AsQueryable();

        // =========================================================
        // Record-Level Visibility Scope (D-11)
        // =========================================================
        // Applied before any caller-supplied filter, counting, or
        // pagination so a scoped caller can never widen the result
        // set by supplying filter values.

        query =
            await _visibilityService.ApplyViewScopeAsync(
                query,
                ct);

        // =========================================================
        // My Department (D-11)
        // =========================================================
        // Server-resolved to the caller's own employee department.
        // Clients cannot target another department through this flag.

        if (filter.MyDepartment == true)
        {
            var callerDepartmentId =
                await _visibilityService
                    .GetCallerDepartmentIdAsync(ct);

            if (!callerDepartmentId.HasValue)
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "No employee department is associated with the current user.");
            }

            var myDepartmentId =
                callerDepartmentId.Value;

            query =
                query.Where(
                    x =>
                        x.AssignedDepartmentId == myDepartmentId);
        }

        // =========================================================
        // Awaiting Triage (D-11)
        // =========================================================
        // Tickets that have not yet been routed to a responsible
        // department and have no individual assignee.

        if (filter.AwaitingTriage == true)
        {
            query =
                query.Where(
                    x =>
                        x.AssignedDepartmentId == null &&
                        x.AssignedToEmployeeId == null);
        }

        // =========================================================
        // Search
        // =========================================================

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search =
                filter.Search.Trim();

            query =
                query.Where(
                    x =>
                        x.TicketNumber.Contains(search) ||
                        x.Title.Contains(search) ||
                        x.Description.Contains(search));
        }

        // =========================================================
        // Status
        // =========================================================

        if (filter.Status.HasValue)
        {
            if (!Enum.IsDefined(
                    typeof(TicketStatus),
                    filter.Status.Value))
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "Invalid ticket status.");
            }

            query =
                query.Where(
                    x =>
                        (int)x.Status ==
                        filter.Status.Value);
        }

        // =========================================================
        // Priority
        // =========================================================

        if (filter.Priority.HasValue)
        {
            if (!Enum.IsDefined(
                    typeof(TicketPriority),
                    filter.Priority.Value))
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "Invalid ticket priority.");
            }

            query =
                query.Where(
                    x =>
                        (int)x.Priority ==
                        filter.Priority.Value);
        }

        // =========================================================
        // Category
        // =========================================================

        if (filter.CategoryId.HasValue)
        {
            if (filter.CategoryId.Value <= 0)
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "Invalid category ID.");
            }

            query =
                query.Where(
                    x =>
                        x.CategoryId ==
                        filter.CategoryId.Value);
        }

        // =========================================================
        // Assigned Employee
        // =========================================================

        if (filter.AssignedToEmployeeId.HasValue)
        {
            if (filter.AssignedToEmployeeId.Value <= 0)
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "Invalid assigned employee ID.");
            }

            query =
                query.Where(
                    x =>
                        x.AssignedToEmployeeId ==
                        filter.AssignedToEmployeeId.Value);
        }

        // =========================================================
        // Assigned Department
        // =========================================================

        if (filter.AssignedDepartmentId.HasValue)
        {
            if (filter.AssignedDepartmentId.Value <= 0)
            {
                return Result<PagedResult<TicketDto>>.Failure(
                    "Invalid assigned department ID.");
            }

            query =
                query.Where(
                    x =>
                        x.AssignedDepartmentId ==
                        filter.AssignedDepartmentId.Value);
        }

        // =========================================================
        // From Date
        // =========================================================

        // Calendar-date bounds: date-only query values arrive as
        // DateTime with Kind = Unspecified and are compared against the
        // UTC CreatedOn column, so the selected dates are read as UTC
        // calendar days (same convention as OvertimeReportQueries).

        if (filter.FromDate.HasValue)
        {
            var fromDate =
                filter.FromDate.Value.Date;

            query =
                query.Where(
                    x =>
                        x.CreatedOn >=
                        fromDate);
        }

        // =========================================================
        // To Date
        // =========================================================

        if (filter.ToDate.HasValue)
        {
            // Exclusive upper bound so the whole ToDate day is included
            // and no precision-dependent end-of-day value is needed.
            // 9999-12-31 has no following day: no upper bound is added, so
            // every value on the final calendar day (including the exact
            // DateTime.MaxValue instant) stays included.
            var toDateDay =
                filter.ToDate.Value.Date;

            if (toDateDay < DateTime.MaxValue.Date)
            {
                var toDateExclusive =
                    toDateDay.AddDays(1);

                query =
                    query.Where(
                        x =>
                            x.CreatedOn <
                            toDateExclusive);
            }
        }

        // =========================================================
        // Total Count
        // =========================================================

        var totalCount =
            await query.CountAsync(ct);

        // =========================================================
        // Pagination
        // =========================================================

        var skip =
            (filter.PageNumber - 1) *
            filter.PageSize;

        // =========================================================
        // Projection
        // =========================================================

        var tickets =
            await query
                .OrderByDescending(x => x.CreatedOn)
                .ThenByDescending(x => x.Id)
                .Select(
                    x => new TicketDto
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
                            x.Category.Name,
                        CreatedByName =
                  _context.Users
                      .Where(u => u.Id == x.CreatedBy)
                      .Select(u => u.FullName)
                      .FirstOrDefault(),

                        AssignedToEmployeeId =
                            x.AssignedToEmployeeId,

                        AssignedToEmployeeName =
                            x.AssignedToEmployee != null
                                ? x.AssignedToEmployee.User.UserName
                                : null,

                        AssignedDepartmentId =
                            x.AssignedDepartmentId,

                        AssignedDepartmentName =
                            x.AssignedDepartment != null
                                ? x.AssignedDepartment.NameEn
                                : null,

                        ResolvedOn =
                            x.ResolvedOn,

                        ClosedOn =
                            x.ClosedOn,

                        DueOn =
                            x.DueOn,

                        CreatedOn =
                            x.CreatedOn
                    })
                .Skip(skip)
                .Take(filter.PageSize)
                .ToListAsync(ct);

        // =========================================================
        // Result
        // =========================================================

        var pagedResult =
            new PagedResult<TicketDto>(
                tickets,
                totalCount,
                filter.PageNumber,
                filter.PageSize);

        return Result<PagedResult<TicketDto>>.Succeeded(
            pagedResult);
    }


    // =========================================================
    // Update - Partial Update
    // =========================================================

   
    public async Task<Result<TicketDto>> UpdateAsync(
    int id,
    UpdateTicketDto dto,
    CancellationToken ct = default)
    {
        // =========================================================
        // Validate
        // =========================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var updateValidation =
            await _updateTicketValidator.ValidateAsync(dto, ct);

        if (!updateValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }

        // =========================================================
        // Get Ticket
        // =========================================================

        var ticket =
            await _context.Tickets
                .FirstOrDefaultAsync(
                    x => x.Id == id,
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
        // Closed or Cancelled Ticket
        // =========================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Closed tickets cannot be modified.");
        }

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketDto>.Failure(
                "Cancelled tickets cannot be modified.");
        }

        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            ticket.Title,
            ticket.Description,
            ticket.CategoryId,
            ticket.Priority,
            ticket.DueOn
        };

        var hasChanges = false;

        // =========================================================
        // Title
        // =========================================================

        if (dto.Title is not null)
        {
            if (string.IsNullOrWhiteSpace(dto.Title))
            {
                return Result<TicketDto>.Failure(
                    "Ticket title cannot be empty.");
            }

            var title = dto.Title.Trim();

            if (!string.Equals(
                    ticket.Title,
                    title,
                    StringComparison.Ordinal))
            {
                ticket.Title = title;

                hasChanges = true;
            }
        }

        // =========================================================
        // Description
        // =========================================================

        if (dto.Description is not null)
        {
            if (string.IsNullOrWhiteSpace(dto.Description))
            {
                return Result<TicketDto>.Failure(
                    "Ticket description cannot be empty.");
            }

            var description =
                dto.Description.Trim();

            if (!string.Equals(
                    ticket.Description,
                    description,
                    StringComparison.Ordinal))
            {
                ticket.Description = description;

                hasChanges = true;
            }
        }

        // =========================================================
        // Category
        // =========================================================

        if (dto.CategoryId.HasValue)
        {
            if (dto.CategoryId.Value <= 0)
            {
                return Result<TicketDto>.Failure(
                    "Invalid ticket category ID.");
            }

            if (ticket.CategoryId != dto.CategoryId.Value)
            {
                var categoryExists =
                    await _context.TicketCategories
                        .AsNoTracking()
                        .AnyAsync(
                            x =>
                                x.Id == dto.CategoryId.Value &&
                                x.IsActive,
                            ct);

                if (!categoryExists)
                {
                    return Result<TicketDto>.Failure(
                        "Ticket category not found or inactive.");
                }

                ticket.CategoryId =
                    dto.CategoryId.Value;

                hasChanges = true;
            }
        }

        // =========================================================
        // Priority
        // =========================================================

        if (dto.Priority.HasValue)
        {
            if (!Enum.IsDefined(
                    typeof(TicketPriority),
                    dto.Priority.Value))
            {
                return Result<TicketDto>.Failure(
                    "Invalid ticket priority.");
            }

            if (ticket.Priority != dto.Priority.Value)
            {
                ticket.Priority =
                    dto.Priority.Value;

                hasChanges = true;
            }
        }

        // =========================================================
        // Due Date
        // =========================================================

        // Presence-aware: omitted DueOn preserves the stored value,
        // explicit null clears it, supplied value updates it.
        if (dto.IsDueOnSet && ticket.DueOn != dto.DueOn)
        {
            ticket.DueOn =
                dto.DueOn;

            hasChanges = true;
        }

        // =========================================================
        // No Changes
        // =========================================================

        if (!hasChanges)
        {
            return Result<TicketDto>.Failure(
                "No changes were provided.");
        }

        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(ct);

        // =========================================================
        // New Values
        // =========================================================

        var newValues = new
        {
            ticket.Title,
            ticket.Description,
            ticket.CategoryId,
            ticket.Priority,
            ticket.DueOn
        };

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            oldValues,
            newValues,
            ct);
        // =====================================================
        // Get Creator Name
        // =====================================================

        var createdByName =
            await _context.Users
                .AsNoTracking()
                .Where(
                    x =>
                        x.Id == ticket.CreatedBy)
                .Select(
                    x =>
                        x.FullName)
                .FirstOrDefaultAsync(ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketDto>.Succeeded(
            ticket.ToDto(createdByName),
            "Ticket retrieved successfully.");
    }



    // =========================================================
    // Change Status
    // =========================================================

  
  public async Task<Result<TicketDto>> ChangeStatusAsync(
    ChangeTicketStatusDto dto,
    CancellationToken ct = default)
    {
        // =========================================================
        // Validate
        // =========================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var statusValidation =
            await _changeTicketStatusValidator.ValidateAsync(dto, ct);

        if (!statusValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    statusValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        if (!Enum.IsDefined(
                typeof(TicketStatus),
                dto.Status))
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket status.");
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
        // Closed Ticket
        // =========================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Closed tickets cannot be modified.");
        }

        // =========================================================
        // Old Status
        // =========================================================

        var oldStatus =
            ticket.Status;

        // =========================================================
        // Same Status
        // =========================================================

        if (oldStatus == dto.Status)
        {
            return Result<TicketDto>.Failure(
                "Ticket is already in this status.");
        }

        // =========================================================
        // Validate Transition
        // =========================================================

        if (!IsValidStatusTransition(
                oldStatus,
                dto.Status))
        {
            return Result<TicketDto>.Failure(
                $"Cannot change ticket status from " +
                $"{oldStatus} to {dto.Status}.");
        }

        // =========================================================
        // Status Rules
        // =========================================================

        var now = DateTime.UtcNow;

        switch (dto.Status)
        {
            case TicketStatus.Resolved:

                ticket.ResolvedOn = now;

                break;

            case TicketStatus.Closed:

                if (!ticket.ResolvedOn.HasValue)
                {
                    return Result<TicketDto>.Failure(
                        "Ticket must be resolved before it can be closed.");
                }

                ticket.ClosedOn = now;

                break;

            case TicketStatus.Open:

                ticket.ResolvedOn = null;
                ticket.ClosedOn = null;

                break;

            case TicketStatus.InProgress:

                break;
        }

        // =========================================================
        // Update Status
        // =========================================================

        ticket.Status =
            dto.Status;

        // =========================================================
        // History Action
        // =========================================================

        var historyAction =
            dto.Status switch
            {
                TicketStatus.Resolved =>
                    TicketHistoryAction.Resolved,

                TicketStatus.Closed =>
                    TicketHistoryAction.Closed,

                _ =>
                    TicketHistoryAction.StatusChanged
            };

        // =========================================================
        // Create History
        // =========================================================

        await CreateHistoryAsync(
            ticket,
            historyAction,
            oldStatus.ToString(),
            ticket.Status.ToString(),
            dto.Notes,
            ct);

        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(ct);

        // =========================================================
        // Notification - T3 Ticket Status Changed
        // =========================================================

        await NotifyTicketAsync(
            ticket,
            includeReporter: true,
            includeAssignee: true,
            title: "Ticket Status Changed",
            message:
                $"Ticket {ticket.TicketNumber} status changed from {oldStatus} to {ticket.Status}.",
            type: dto.Status switch
            {
                TicketStatus.Resolved => NotificationType.Success,
                TicketStatus.Closed => NotificationType.Success,
                TicketStatus.Cancelled => NotificationType.Warning,
                _ => NotificationType.Info
            },
            priority: ticket.Priority == TicketPriority.Critical
                ? NotificationPriority.High
                : NotificationPriority.Normal,
            ct);

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            new
            {
                Status = oldStatus.ToString()
            },
            new
            {
                Status = ticket.Status.ToString(),
                Notes = dto.Notes
            },
            ct);

        // =========================================================
        // Get Updated Ticket
        // =========================================================

        var updatedTicket =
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
                            ? x.Category.Name ?? string.Empty
                            : string.Empty,

                    CreatedByName =
                        _context.Users
                            .Where(u => u.Id == x.CreatedBy)
                            .Select(u => u.FullName)
                            .FirstOrDefault(),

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
                .FirstOrDefaultAsync(ct);

        if (updatedTicket is null)
        {
            return Result<TicketDto>.Failure(
                "Ticket could not be retrieved after status change.");
        }

        // =========================================================
        // Result
        // =========================================================

        return Result<TicketDto>.Succeeded(
            updatedTicket,
            "Ticket status changed successfully.");
    }


    // =========================================================
    // Change Priority
    // =========================================================

public async Task<Result<TicketDto>> ChangePriorityAsync(
    ChangeTicketPriorityDto dto,
    CancellationToken ct = default)
    {
        // =========================================================
        // Validate
        // =========================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var priorityValidation =
            await _changeTicketPriorityValidator.ValidateAsync(dto, ct);

        if (!priorityValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    priorityValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        if (!Enum.IsDefined(
                typeof(TicketPriority),
                dto.Priority))
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket priority.");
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
        // Closed Ticket
        // =========================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Closed tickets cannot be modified.");
        }

        // =========================================================
        // Cancelled Ticket
        // =========================================================

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketDto>.Failure(
                "Cancelled tickets cannot be modified.");
        }

        // =========================================================
        // Same Priority
        // =========================================================

        if (ticket.Priority == dto.Priority)
        {
            return Result<TicketDto>.Failure(
                "Ticket is already using this priority.");
        }

        // =========================================================
        // Old Priority
        // =========================================================

        var oldPriority =
            ticket.Priority;

        // =========================================================
        // Update Priority
        // =========================================================

        ticket.Priority =
            dto.Priority;

        // =========================================================
        // Create History
        // =========================================================

        await CreateHistoryAsync(
            ticket,
            TicketHistoryAction.PriorityChanged,
            oldPriority.ToString(),
            ticket.Priority.ToString(),
            dto.Notes,
            ct);

        // =========================================================
        // Save Changes
        // =========================================================

        await _context.SaveChangesAsync(ct);

        // =========================================================
        // Notification - T4 Ticket Priority Changed
        // =========================================================

        await NotifyTicketAsync(
            ticket,
            includeReporter: false,
            includeAssignee: true,
            title: "Ticket Priority Changed",
            message:
                $"Ticket {ticket.TicketNumber} priority changed from {oldPriority} to {ticket.Priority}.",
            type: NotificationType.Warning,
            priority: ticket.Priority == TicketPriority.Critical
                ? NotificationPriority.High
                : NotificationPriority.Normal,
            ct);

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            new
            {
                Priority =
                    oldPriority.ToString()
            },
            new
            {
                Priority =
                    ticket.Priority.ToString(),

                Notes =
                    dto.Notes
            },
            ct);

        // =========================================================
        // Get Creator Name
        // =========================================================

        var createdByName =
            await _context.Users
                .AsNoTracking()
                .Where(
                    x =>
                        x.Id == ticket.CreatedBy)
                .Select(
                    x =>
                        x.FullName)
                .FirstOrDefaultAsync(ct);

        // =========================================================
        // Result
        // =========================================================

        return Result<TicketDto>.Succeeded(
            ticket.ToDto(createdByName),
            "Ticket priority changed successfully.");
    }





    // =========================================================
    // Start Ticket
    // =========================================================

    public async Task<Result<TicketDto>> StartAsync(
        TicketActionDto dto,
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

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        // =====================================================
        // Change Status
        // =====================================================

        return await ChangeStatusAsync(
            new ChangeTicketStatusDto
            {
                TicketId = dto.TicketId,
                Status = TicketStatus.InProgress,
                Notes = dto.Notes
            },
            ct);
    }


    // =========================================================
    // Resolve Ticket
    // =========================================================

    public async Task<Result<TicketDto>> ResolveAsync(
         TicketActionDto dto,
         CancellationToken ct = default)
    {
        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        return await ChangeStatusAsync(
            new ChangeTicketStatusDto
            {
                TicketId = dto.TicketId,
                Status = TicketStatus.Resolved,
                Notes = dto.Notes
            },
            ct);
    }
     
     
     
     
     // =========================================================
     // Close Ticket
     // =========================================================
     
     public async Task<Result<TicketDto>> CloseAsync(
         TicketActionDto dto,
         CancellationToken ct = default)
    {
        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketDto>.Failure(
                "Invalid ticket ID.");
        }

        return await ChangeStatusAsync(
            new ChangeTicketStatusDto
            {
                TicketId = dto.TicketId,
                Status = TicketStatus.Closed,
                Notes = dto.Notes
            },
            ct);
    }


    // =========================================================
    // Reopen Ticket
    // =========================================================


   public async Task<Result<TicketDto>> ReopenAsync(
    TicketActionDto dto,
    CancellationToken ct = default)
    {
        // =========================================================
        // Validate
        // =========================================================

        if (dto is null)
        {
            return Result<TicketDto>.Failure(
                "Request is required.");
        }

        var reopenValidation =
            await _ticketActionValidator.ValidateAsync(dto, ct);

        if (!reopenValidation.IsValid)
        {
            return Result<TicketDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    reopenValidation.Errors.Select(x => x.ErrorMessage)));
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
        // Validate Status
        // =========================================================

        if (ticket.Status != TicketStatus.Resolved &&
            ticket.Status != TicketStatus.Closed)
        {
            return Result<TicketDto>.Failure(
                "Only resolved or closed tickets can be reopened.");
        }

        // =========================================================
        // Validate Assignment
        // =========================================================
        // D-11 M1: a department-only route is a valid reopen target.
        // The ticket must carry either an individual assignee or a
        // responsible department; neither may be absent.

        if (!ticket.AssignedToEmployeeId.HasValue &&
            !ticket.AssignedDepartmentId.HasValue)
        {
            return Result<TicketDto>.Failure(
                "Ticket cannot be reopened because it has no assigned employee or responsible department.");
        }

        // =========================================================
        // Store Previous Values
        // =========================================================

        var oldStatus =
            ticket.Status;

        var employeeId =
            ticket.AssignedToEmployeeId;

        var departmentId =
            ticket.AssignedDepartmentId;

        // =========================================================
        // Begin Transaction
        // =========================================================

        await using var transaction =
            await _context.Database.BeginTransactionAsync(ct);

        try
        {
            // =====================================================
            // Step 1 - Reopen Ticket
            // =====================================================

            ticket.Status =
                TicketStatus.Open;

            ticket.ResolvedOn = null;
            ticket.ClosedOn = null;


            // =====================================================
            // History - Reopened
            // =====================================================

            await CreateHistoryAsync(
                ticket,
                TicketHistoryAction.Reopened,
                oldStatus.ToString(),
                TicketStatus.Open.ToString(),
                dto.Notes,
                ct);


            // =====================================================
            // Step 2 - Assign Ticket Again
            // =====================================================

            ticket.Status =
                TicketStatus.Assigned;


            // =====================================================
            // Create New Assignment
            // =====================================================
            // D-11 M1: an individual assignee gets a new current
            // TicketAssignment row (unchanged employee path). A
            // department-only route carries no assignment row
            // (EmployeeId is a required FK); the reopened routing is
            // recorded in history only, matching AssignAsync's
            // department-only behavior.

            if (employeeId.HasValue)
            {
                var assignment =
                    new TicketAssignment
                    {
                        TicketId = ticket.Id,
                        EmployeeId = employeeId.Value,
                        DepartmentId = departmentId,
                        IsCurrent = true
                    };

                await _context.TicketAssignments.AddAsync(
                    assignment,
                    ct);
            }


            // =====================================================
            // History - Assigned
            // =====================================================

            string? reopenAssignLabel;

            if (employeeId.HasValue)
            {
                reopenAssignLabel =
                    employeeId.Value.ToString();
            }
            else
            {
                reopenAssignLabel =
                    departmentId.HasValue
                        ? await _context.Departments
                            .AsNoTracking()
                            .Where(
                                x =>
                                    x.Id == departmentId.Value)
                            .Select(
                                x =>
                                    x.NameEn)
                            .FirstOrDefaultAsync(ct)
                        : null;
            }

            await CreateHistoryAsync(
                ticket,
                TicketHistoryAction.Assigned,
                null,
                reopenAssignLabel,
                "Ticket reassigned automatically after reopening.",
                ct);


            // =====================================================
            // Save All Changes
            // =====================================================

            await _context.SaveChangesAsync(ct);


            // =====================================================
            // Commit Transaction
            // =====================================================

            await transaction.CommitAsync(ct);
        }
        catch
        {
            // =====================================================
            // Rollback
            // =====================================================

            await transaction.RollbackAsync(ct);

            throw;
        }

        // =========================================================
        // Notification - T3 Ticket Reopened (after commit)
        // =========================================================

        await NotifyTicketAsync(
            ticket,
            includeReporter: true,
            includeAssignee: true,
            title: "Ticket Reopened",
            message:
                $"Ticket {ticket.TicketNumber} has been reopened.",
            type: NotificationType.Info,
            priority: ticket.Priority == TicketPriority.Critical
                ? NotificationPriority.High
                : NotificationPriority.Normal,
            ct);

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(Ticket),
            ticket.Id.ToString(),
            new
            {
                Status = oldStatus.ToString()
            },
            new
            {
                Status = ticket.Status.ToString(),
                AssignedToEmployeeId = employeeId,
                AssignedDepartmentId = departmentId,
                Notes = dto.Notes
            },
            ct);


        // =========================================================
        // Get Updated Ticket
        // =========================================================

        var updatedTicket =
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
                            ? x.Category.Name ?? string.Empty
                            : string.Empty,

                    CreatedByName =
                        _context.Users
                            .Where(u => u.Id == x.CreatedBy)
                            .Select(u => u.FullName)
                            .FirstOrDefault(),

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
                .FirstOrDefaultAsync(ct);

        if (updatedTicket is null)
        {
            return Result<TicketDto>.Failure(
                "Ticket could not be retrieved after reopening.");
        }


        // =========================================================
        // Result
        // =========================================================

        return Result<TicketDto>.Succeeded(
            updatedTicket,
            "Ticket reopened and reassigned successfully.");
    }






    // =========================================================
    // Delete Ticket
    // =========================================================

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken ct = default)
    {
        // =========================================================
        // Validate ID
        // =========================================================

        if (id <= 0)
        {
            return Result.Failure(
                "Invalid ticket ID.");
        }

        // =========================================================
        // Get Ticket
        // =========================================================

        var ticket =
            await _context.Tickets
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (ticket is null)
        {
            return Result.Failure(
                "Ticket not found.");
        }

        // =========================================================
        // Record-Level Visibility (D-11)
        // =========================================================

        if (!await _visibilityService.CanViewAsync(ticket, ct))
        {
            return Result.Failure(
                "Ticket not found.");
        }

        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            ticket.TicketNumber,
            ticket.Title,
            Status = ticket.Status.ToString(),
            Priority = ticket.Priority.ToString(),
            ticket.IsActive,
            ticket.IsDeleted
        };

        // =========================================================
        // Soft Delete
        // =========================================================

        ticket.IsDeleted = true;
        ticket.IsActive = false;

        await _context.SaveChangesAsync(ct);

        // =========================================================
        // Audit
        // =========================================================

        await TryLogAuditAsync(
            AuditActions.Delete,
            nameof(Ticket),
            ticket.Id.ToString(),
            oldValues,
            new
            {
                ticket.TicketNumber,
                ticket.Title,
                Status = ticket.Status.ToString(),
                Priority = ticket.Priority.ToString(),
                ticket.IsActive,
                ticket.IsDeleted
            },
            ct);

        // =========================================================
        // Result
        // =========================================================

        return Result.Succeeded(
            "Ticket deleted successfully.");
    }



    // =========================================================
    // Status Transition Rules
    // =========================================================

    private static bool IsValidStatusTransition(
      TicketStatus currentStatus,
      TicketStatus newStatus)
    {
        return currentStatus switch
        {
            // =====================================================
            // Open
            // =====================================================

            TicketStatus.Open =>
                newStatus == TicketStatus.Cancelled,


            // =====================================================
            // Assigned
            // =====================================================

            TicketStatus.Assigned =>
                newStatus == TicketStatus.InProgress ||
                newStatus == TicketStatus.Cancelled,


            // =====================================================
            // In Progress
            // =====================================================

            TicketStatus.InProgress =>
                newStatus == TicketStatus.Pending ||
                newStatus == TicketStatus.Resolved ||
                newStatus == TicketStatus.Cancelled,


            // =====================================================
            // Pending
            // =====================================================

            TicketStatus.Pending =>
                newStatus == TicketStatus.InProgress ||
                newStatus == TicketStatus.Cancelled,


            // =====================================================
            // Resolved
            // =====================================================

            TicketStatus.Resolved =>
                newStatus == TicketStatus.Closed ||
                newStatus == TicketStatus.InProgress,


            // =====================================================
            // Closed
            // =====================================================

            TicketStatus.Closed =>
                false,


            // =====================================================
            // Cancelled
            // =====================================================

            TicketStatus.Cancelled =>
                false,


            _ => false
        };
    }

// =====================================================
// Create Ticket History
// =====================================================

  private async Task CreateHistoryAsync(
    Ticket ticket,
    TicketHistoryAction action,
    string? oldValue = null,
    string? newValue = null,
    string? notes = null,
    CancellationToken ct = default)
    {
        if (ticket is null)
            throw new ArgumentNullException(nameof(ticket));

        var history = new TicketHistory
        {
          
            Ticket = ticket,

            Action = action,

            OldValue = BoundHistoryValue(oldValue),

            NewValue = BoundHistoryValue(newValue),

            Notes = BoundHistoryValue(notes)
        };

        await _context.TicketHistories.AddAsync(
            history,
            ct);
    }

    // TicketHistory OldValue/NewValue/Notes are limited to 2000 characters
    // at the persistence layer (History values such as employee FullName are
    // stored as nvarchar(max) and are otherwise unbounded). Bounded
    // representation keeps writes from failing at SaveChanges.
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
    // an error response (same best-effort pattern as NotifyTicketAsync).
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

