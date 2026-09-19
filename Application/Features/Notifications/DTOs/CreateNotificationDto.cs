using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Notifications.DTOs;

public class CreateNotificationDto
{
    public string RecipientUserId { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string Message { get; set; } = null!;

    public NotificationType Type { get; set; } = NotificationType.Info;

    public NotificationPriority Priority { get; set; } = NotificationPriority.Normal;

    public string? Module { get; set; }

    public string? EntityType { get; set; }

    public int? EntityId { get; set; }
}
