using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Notifications.DTOs;

namespace MicroERP.Application.Features.Notifications.Interfaces;

public interface INotificationService
{
    Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default);

    Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default);

    Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default);
}
