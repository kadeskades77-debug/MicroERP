using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;

namespace MicroERP.Domin.Entities.Notifications
{
    public class Notification : BaseEntity
    {
        public string RecipientUserId { get; set; } = null!;

        public string Title { get; set; } = null!;

        public string Message { get; set; } = null!;

        public NotificationType Type { get; set; } = NotificationType.Info;

        public NotificationPriority Priority { get; set; } = NotificationPriority.Normal;

        public string? Module { get; set; }

        public string? EntityType { get; set; }

        public int? EntityId { get; set; }

        public bool IsRead { get; set; } = false;

        public DateTime? ReadAt { get; set; }

        // Navigation
        public ApplicationUser RecipientUser { get; set; } = null!;
    }
}
