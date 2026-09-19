namespace MicroERP.Application.Features.Notifications.DTOs;

public class NotificationFilterDto
{
    public string? Search { get; set; }

    public bool? IsRead { get; set; }

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}
