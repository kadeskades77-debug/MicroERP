using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Notifications.DTOs;

public class NotificationDto
{
    public int Id { get; set; }

    public string Title { get; set; } = null!;

    public string Message { get; set; } = null!;

    public NotificationType Type { get; set; }

    public NotificationPriority Priority { get; set; }

    public string? Module { get; set; }

    public string? EntityType { get; set; }

    public int? EntityId { get; set; }

    public bool IsRead { get; set; }

    public DateTime? ReadAt { get; set; }

    public DateTime CreatedOn { get; set; }
}
