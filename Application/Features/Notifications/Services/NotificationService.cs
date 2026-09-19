using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Notifications.Services;

public class NotificationService : INotificationService
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public NotificationService(
        IApplicationDbContext context,
        ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default)
    {
        if (dto is null)
        {
            return Result<NotificationDto>.Failure(
                "Notification data is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.RecipientUserId))
        {
            return Result<NotificationDto>.Failure(
                "Recipient user ID is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<NotificationDto>.Failure(
                "Title is required.");
        }

        if (dto.Title.Length > 250)
        {
            return Result<NotificationDto>.Failure(
                "Title cannot exceed 250 characters.");
        }

        if (string.IsNullOrWhiteSpace(dto.Message))
        {
            return Result<NotificationDto>.Failure(
                "Message is required.");
        }

        if (dto.Message.Length > 2000)
        {
            return Result<NotificationDto>.Failure(
                "Message cannot exceed 2000 characters.");
        }

        var notification = new Notification
        {
            RecipientUserId = dto.RecipientUserId,
            Title = dto.Title.Trim(),
            Message = dto.Message.Trim(),
            Type = dto.Type,
            Priority = dto.Priority,
            Module = dto.Module,
            EntityType = dto.EntityType,
            EntityId = dto.EntityId
        };

        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync(ct);

        var resultDto = new NotificationDto
        {
            Id = notification.Id,
            Title = notification.Title,
            Message = notification.Message,
            Type = notification.Type,
            Priority = notification.Priority,
            Module = notification.Module,
            EntityType = notification.EntityType,
            EntityId = notification.EntityId,
            IsRead = notification.IsRead,
            ReadAt = notification.ReadAt,
            CreatedOn = notification.CreatedOn
        };

        return Result<NotificationDto>.Succeeded(resultDto, "Notification created successfully.");
    }

    public async Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default)
    {
        if (notificationId <= 0)
        {
            return Result.Failure(
                "Invalid notification ID.");
        }

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Failure(
                "User is not authenticated.");
        }

        var notification = await _context.Notifications
            .FirstOrDefaultAsync(x => x.Id == notificationId, ct);

        if (notification is null)
        {
            return Result.Failure(
                "Notification not found.");
        }

        if (notification.RecipientUserId != userId)
        {
            return Result.Failure(
                "You are not authorized to modify this notification.");
        }

        if (notification.IsRead)
        {
            return Result.Succeeded(
                "Notification is already marked as read.");
        }

        notification.IsRead = true;
        notification.ReadAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(ct);

        return Result.Succeeded(
            "Notification marked as read successfully.");
    }

    public async Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Failure(
                "User is not authenticated.");
        }

        var unreadNotifications = await _context.Notifications
            .Where(x => x.RecipientUserId == userId && !x.IsRead)
            .ToListAsync(ct);

        if (unreadNotifications.Count == 0)
        {
            return Result.Succeeded(
                "All notifications are already marked as read.");
        }

        var now = DateTime.UtcNow;

        foreach (var notification in unreadNotifications)
        {
            notification.IsRead = true;
            notification.ReadAt = now;
        }

        await _context.SaveChangesAsync(ct);

        return Result.Succeeded(
            $"{unreadNotifications.Count} notification(s) marked as read successfully.");
    }
}
