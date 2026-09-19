using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Notifications.Queries;

public class NotificationQueries : INotificationQueries
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public NotificationQueries(
        IApplicationDbContext context,
        ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<PagedResult<NotificationListDto>>> GetMyNotificationsAsync(
        NotificationFilterDto filter,
        CancellationToken ct = default)
    {
        if (filter is null)
        {
            return Result<PagedResult<NotificationListDto>>.Failure(
                "Filter is required.");
        }

        if (filter.PageNumber < 1)
        {
            return Result<PagedResult<NotificationListDto>>.Failure(
                "Page number must be greater than zero.");
        }

        if (filter.PageSize < 1)
        {
            return Result<PagedResult<NotificationListDto>>.Failure(
                "Page size must be greater than zero.");
        }

        if (filter.PageSize > 100)
        {
            return Result<PagedResult<NotificationListDto>>.Failure(
                "Page size cannot exceed 100.");
        }

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<PagedResult<NotificationListDto>>.Failure(
                "User is not authenticated.");
        }

        var query = _context.Notifications
            .AsNoTracking()
            .AsQueryable()
            .Where(x => x.RecipientUserId == userId);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(x =>
                x.Title.Contains(search) ||
                x.Message.Contains(search));
        }

        if (filter.IsRead.HasValue)
        {
            query = query.Where(x => x.IsRead == filter.IsRead.Value);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(x => x.CreatedOn)
            .ThenByDescending(x => x.Id)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(x => new NotificationListDto
            {
                Id = x.Id,
                Title = x.Title,
                Message = x.Message,
                Type = x.Type,
                Priority = x.Priority,
                Module = x.Module,
                EntityType = x.EntityType,
                EntityId = x.EntityId,
                IsRead = x.IsRead,
                CreatedOn = x.CreatedOn
            })
            .ToListAsync(ct);

        var pagedResult = new PagedResult<NotificationListDto>(
            items,
            totalCount,
            filter.PageNumber,
            filter.PageSize);

        return Result<PagedResult<NotificationListDto>>.Succeeded(pagedResult);
    }

    public async Task<Result<int>> GetMyUnreadCountAsync(
        CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<int>.Failure(
                "User is not authenticated.");
        }

        var count = await _context.Notifications
            .AsNoTracking()
            .Where(x => x.RecipientUserId == userId && !x.IsRead)
            .CountAsync(ct);

        return Result<int>.Succeeded(count);
    }
}
