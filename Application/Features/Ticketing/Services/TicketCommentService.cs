using FluentValidation;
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

public class TicketCommentService : ITicketCommentService
{
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _notificationService;
    private readonly INotificationRecipientResolver _notificationRecipientResolver;
    private readonly ITicketVisibilityService _visibilityService;
    private readonly IValidator<AddTicketCommentDto> _addCommentValidator;
    private readonly IValidator<UpdateTicketCommentDto> _updateCommentValidator;

    public TicketCommentService(
        IApplicationDbContext context,
        IAuditService auditService,
        ICurrentUserService currentUser,
        INotificationService notificationService,
        INotificationRecipientResolver notificationRecipientResolver,
        ITicketVisibilityService visibilityService,
        IValidator<AddTicketCommentDto> addCommentValidator,
        IValidator<UpdateTicketCommentDto> updateCommentValidator)
    {
        _context = context;
        _auditService = auditService;
        _currentUser = currentUser;
        _notificationService = notificationService;
        _notificationRecipientResolver = notificationRecipientResolver;
        _visibilityService = visibilityService;
        _addCommentValidator = addCommentValidator;
        _updateCommentValidator = updateCommentValidator;
    }

    // =========================================================
    // Notifications
    // =========================================================

    private async Task NotifyTicketCommentAsync(
        Ticket ticket,
        string comment,
        CancellationToken ct)
    {
        try
        {
            var recipients =
                new HashSet<string>(StringComparer.Ordinal);

            var assigneeUserId =
                await _notificationRecipientResolver.ResolveTicketRecipientAsync(
                    ticket.AssignedToEmployeeId,
                    ticket.AssignedDepartmentId,
                    ct);

            if (!string.IsNullOrWhiteSpace(assigneeUserId))
            {
                recipients.Add(assigneeUserId);
            }

            if (!string.IsNullOrWhiteSpace(ticket.CreatedBy))
            {
                recipients.Add(ticket.CreatedBy);
            }

            var actorUserId = _currentUser.UserId;

            if (!string.IsNullOrWhiteSpace(actorUserId))
            {
                recipients.Remove(actorUserId);
            }

            var message =
                $"A new comment was added to ticket {ticket.TicketNumber}: {comment}";

            if (message.Length > 2000)
            {
                message = message[..1997] + "...";
            }

            foreach (var recipientUserId in recipients)
            {
                try
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId = recipientUserId,
                            Title = "New Comment on Ticket",
                            Message = message,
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
        }
        catch
        {
            // Notification failure must not affect the ticket operation.
        }
    }


    // =========================================================
    // Create Comment
    // =========================================================


public async Task<Result<TicketCommentDto>> CreateAsync(
    AddTicketCommentDto dto,
    CancellationToken ct = default)
    {
        // =====================================================
        // Validate Request
        // =====================================================

        if (dto is null)
        {
            return Result<TicketCommentDto>.Failure(
                "Request is required.");
        }

        var createValidation =
            await _addCommentValidator.ValidateAsync(dto, ct);

        if (!createValidation.IsValid)
        {
            return Result<TicketCommentDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.TicketId <= 0)
        {
            return Result<TicketCommentDto>.Failure(
                "Invalid ticket ID.");
        }

        if (string.IsNullOrWhiteSpace(dto.Comment))
        {
            return Result<TicketCommentDto>.Failure(
                "Comment is required.");
        }

        var commentText =
            dto.Comment.Trim();

        if (commentText.Length > 5000)
        {
            return Result<TicketCommentDto>.Failure(
                "Comment cannot exceed 5000 characters.");
        }

        // =====================================================
        // Current User
        // =====================================================

        var userId =
            _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<TicketCommentDto>.Failure(
                "Current user could not be determined.");
        }

        // =====================================================
        // Get Employee
        // =====================================================

        var employee =
            await _context.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.UserId == userId &&
                        x.IsActive,
                    ct);

        if (employee is null)
        {
            return Result<TicketCommentDto>.Failure(
                "Employee not found or inactive.");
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
            return Result<TicketCommentDto>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11)
        // =====================================================

        if (!await _visibilityService.CanViewAsync(ticket, ct))
        {
            return Result<TicketCommentDto>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Closed Ticket
        // =====================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketCommentDto>.Failure(
                "Comments cannot be added to closed tickets.");
        }

        // =====================================================
        // Cancelled Ticket
        // =====================================================

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketCommentDto>.Failure(
                "Comments cannot be added to cancelled tickets.");
        }

        // =====================================================
        // Create Comment
        // =====================================================

        var comment =
            new TicketComment
            {
                TicketId =
                    ticket.Id,

                EmployeeId =
                    employee.Id,

                Comment =
                    commentText
            };

        await _context.TicketComments.AddAsync(
            comment,
            ct);

        // =====================================================
        // Create History
        // =====================================================

        // TicketHistory.NewValue is limited to 2000 characters at the
        // persistence layer, while a comment may be up to 5000 characters.
        // The full comment is preserved in TicketComment.Comment; history
        // stores a bounded representation (same pattern as notification
        // messages above).
        var historyNewValue =
            commentText.Length > 2000
                ? commentText[..1997] + "..."
                : commentText;

        var history =
            new TicketHistory
            {
                TicketId =
                    ticket.Id,

                Action =
                    TicketHistoryAction.CommentAdded,

                OldValue =
                    null,

                NewValue =
                    historyNewValue,

                Notes =
                    null
            };

        await _context.TicketHistories.AddAsync(
            history,
            ct);

        // =====================================================
        // Save Changes
        // =====================================================

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Notification - T5 Ticket Comment Added
        // =====================================================

        await NotifyTicketCommentAsync(
            ticket,
            commentText,
            ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Create,
            nameof(TicketComment),
            comment.Id.ToString(),
            null,
            new
            {
                comment.TicketId,
                comment.EmployeeId,
                comment.Comment
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketCommentDto>.Succeeded(
            comment.ToDto(),
            "Comment added successfully.");
    }


    // =========================================================
    // Update Comment
    // =========================================================

    public async Task<Result<TicketCommentDto>> UpdateAsync(
        int id,
        UpdateTicketCommentDto dto,
        CancellationToken ct = default)
    {
        // =====================================================
        // Validate ID
        // =====================================================

        if (id <= 0)
        {
            return Result<TicketCommentDto>.Failure(
                "Invalid comment ID.");
        }

        // =====================================================
        // Validate DTO
        // =====================================================

        if (dto is null)
        {
            return Result<TicketCommentDto>.Failure(
                "Request is required.");
        }

        var updateValidation =
            await _updateCommentValidator.ValidateAsync(dto, ct);

        if (!updateValidation.IsValid)
        {
            return Result<TicketCommentDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (dto.Comment is null)
        {
            return Result<TicketCommentDto>.Failure(
                "No fields provided for update.");
        }

        // =====================================================
        // Current User
        // =====================================================

        var userId =
            _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<TicketCommentDto>.Failure(
                "Current user could not be determined.");
        }

        // =====================================================
        // Get Employee
        // =====================================================

        var employeeId =
            await _context.Employees
                .AsNoTracking()
                .Where(x =>
                    x.UserId == userId &&
                    x.IsActive)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(ct);

        if (!employeeId.HasValue)
        {
            return Result<TicketCommentDto>.Failure(
                "Employee not found or inactive.");
        }

        // =====================================================
        // Get Comment
        // =====================================================

        var comment =
            await _context.TicketComments
                .Include(x => x.Employee)
                .ThenInclude(x => x.User)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (comment is null)
        {
            return Result<TicketCommentDto>.Failure(
                "Comment not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11 / L1)
        // =====================================================
        // Checked before the ownership rule so a caller cannot
        // distinguish "comment exists on an invisible ticket" from
        // "comment does not exist": both return the same not-found
        // response.

        var parentTicket =
            await _context.Tickets
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == comment.TicketId,
                    ct);

        if (parentTicket is null ||
            !await _visibilityService.CanViewAsync(parentTicket, ct))
        {
            return Result<TicketCommentDto>.Failure(
                "Comment not found.");
        }

        // =====================================================
        // Ownership
        // =====================================================

        if (comment.EmployeeId != employeeId.Value)
        {
            return Result<TicketCommentDto>.Failure(
                "You can only modify your own comments.");
        }

        // =====================================================
        // Get Ticket
        // =====================================================

        var ticket = parentTicket;

        // =====================================================
        // Closed or Cancelled Ticket
        // =====================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result<TicketCommentDto>.Failure(
                "Comments on closed tickets cannot be modified.");
        }

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result<TicketCommentDto>.Failure(
                "Comments on cancelled tickets cannot be modified.");
        }

        // =====================================================
        // Validate Comment
        // =====================================================

        if (string.IsNullOrWhiteSpace(dto.Comment))
        {
            return Result<TicketCommentDto>.Failure(
                "Comment cannot be empty.");
        }

        var newComment =
            dto.Comment.Trim();

        if (newComment.Length > 5000)
        {
            return Result<TicketCommentDto>.Failure(
                "Comment cannot exceed 5000 characters.");
        }

        // =====================================================
        // Check No Change
        // =====================================================

        if (comment.Comment == newComment)
        {
            return Result<TicketCommentDto>.Failure(
                "No changes were made.");
        }

        // =====================================================
        // Old Values
        // =====================================================

        var oldValues = new
        {
            comment.TicketId,
            comment.EmployeeId,
            comment.Comment
        };

        // =====================================================
        // Update
        // =====================================================

        comment.Comment =
            newComment;

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(TicketComment),
            comment.Id.ToString(),
            oldValues,
            new
            {
                comment.TicketId,
                comment.EmployeeId,
                comment.Comment
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketCommentDto>.Succeeded(
      comment.ToDto(),
      "Comment updated successfully.");

    }



    // =========================================================
    // Delete Comment
    // =========================================================

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken ct = default)
    {
        // =====================================================
        // Validate ID
        // =====================================================

        if (id <= 0)
        {
            return Result.Failure(
                "Invalid comment ID.");
        }

        // =====================================================
        // Current User
        // =====================================================

        var userId =
            _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Failure(
                "Current user could not be determined.");
        }

        // =====================================================
        // Get Employee
        // =====================================================

        var employeeId =
            await _context.Employees
                .AsNoTracking()
                .Where(x =>
                    x.UserId == userId &&
                    x.IsActive)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(ct);

        if (!employeeId.HasValue)
        {
            return Result.Failure(
                "Employee not found or inactive.");
        }

        // =====================================================
        // Get Comment
        // =====================================================

        var comment =
            await _context.TicketComments
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (comment is null)
        {
            return Result.Failure(
                "Comment not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11 / L1)
        // =====================================================
        // Checked before the ownership rule so a caller cannot
        // distinguish "comment exists on an invisible ticket" from
        // "comment does not exist": both return the same not-found
        // response.

        var ticket =
            await _context.Tickets
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == comment.TicketId,
                    ct);

        if (ticket is null ||
            !await _visibilityService.CanViewAsync(comment.TicketId, ct))
        {
            return Result.Failure(
                "Comment not found.");
        }

        // =====================================================
        // Ownership
        // =====================================================

        if (comment.EmployeeId != employeeId.Value)
        {
            return Result.Failure(
                "You can only delete your own comments.");
        }

        // =====================================================
        // Ticket Status
        // =====================================================

        if (ticket.Status == TicketStatus.Closed)
        {
            return Result.Failure(
                "Comments on closed tickets cannot be deleted.");
        }

        if (ticket.Status == TicketStatus.Cancelled)
        {
            return Result.Failure(
                "Comments on cancelled tickets cannot be deleted.");
        }

        // =====================================================
        // Old Values
        // =====================================================

        var oldValues = new
        {
            comment.TicketId,
            comment.EmployeeId,
            comment.Comment,
            comment.IsActive,
            comment.IsDeleted
        };

        // =====================================================
        // Soft Delete
        // =====================================================

        comment.IsDeleted = true;
        comment.IsActive = false;

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Delete,
            nameof(TicketComment),
            comment.Id.ToString(),
            oldValues,
            new
            {
                comment.TicketId,
                comment.EmployeeId,
                comment.Comment,
                comment.IsActive,
                comment.IsDeleted
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result.Succeeded(
            "Comment deleted successfully.");
    }



    // =========================================================
    // Get Comments By Ticket
    // =========================================================

    public async Task<Result<List<TicketCommentDto>>>
      GetByTicketIdAsync(
          int ticketId,
          CancellationToken ct = default)
    {
        // =====================================================
        // Validate
        // =====================================================

        if (ticketId <= 0)
        {
            return Result<List<TicketCommentDto>>.Failure(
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
            return Result<List<TicketCommentDto>>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Record-Level Visibility (D-11)
        // =====================================================

        if (!await _visibilityService.CanViewAsync(ticketId, ct))
        {
            return Result<List<TicketCommentDto>>.Failure(
                "Ticket not found.");
        }

        // =====================================================
        // Get Comments
        // =====================================================

        var comments =
            await _context.TicketComments
                .AsNoTracking()
                .Where(x => x.TicketId == ticketId)
                .OrderBy(x => x.CreatedOn)
                .ToListAsync(ct);

        // =====================================================
        // Map
        // =====================================================

        var result =
            comments
                .Select(x => x.ToDto())
                .ToList();

        // =====================================================
        // Result
        // =====================================================

        return Result<List<TicketCommentDto>>.Succeeded(
            result);
    }

    // =========================================================
    // Audit (best effort)
    // =========================================================

    // The business operation is already committed before audit is written,
    // so an audit write failure must not turn a successful operation into
    // an error response (same best-effort pattern as NotifyTicketCommentAsync).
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

