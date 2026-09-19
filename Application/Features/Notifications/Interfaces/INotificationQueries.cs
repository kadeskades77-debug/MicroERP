using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Notifications.DTOs;

namespace MicroERP.Application.Features.Notifications.Interfaces;

public interface INotificationQueries
{
    Task<Result<PagedResult<NotificationListDto>>> GetMyNotificationsAsync(
        NotificationFilterDto filter,
        CancellationToken ct = default);

    Task<Result<int>> GetMyUnreadCountAsync(
        CancellationToken ct = default);
}
