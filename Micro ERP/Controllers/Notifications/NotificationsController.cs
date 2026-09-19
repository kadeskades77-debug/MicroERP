using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Micro_ERP.Controllers.Notifications;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class NotificationsController : BaseApiController
{
    private readonly INotificationQueries _queries;
    private readonly INotificationService _service;

    public NotificationsController(
        INotificationQueries queries,
        INotificationService service)
    {
        _queries = queries;
        _service = service;
    }

    [HttpGet]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] NotificationFilterDto filter,
        CancellationToken cancellationToken)
    {
        var result = await _queries.GetMyNotificationsAsync(
            filter,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(
        CancellationToken cancellationToken)
    {
        var result = await _queries.GetMyUnreadCountAsync(
            cancellationToken);

        return HandleResult(result);
    }

    [HttpPatch("{id}/read")]
    public async Task<IActionResult> MarkAsRead(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _service.MarkAsReadAsync(
            id,
            cancellationToken);

        return HandleResult(result);
    }

    [HttpPatch("read-all")]
    public async Task<IActionResult> MarkAllAsRead(
        CancellationToken cancellationToken)
    {
        var result = await _service.MarkAllAsReadAsync(
            cancellationToken);

        return HandleResult(result);
    }
}
