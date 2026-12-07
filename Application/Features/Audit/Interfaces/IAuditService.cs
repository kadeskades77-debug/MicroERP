using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;

namespace MicroERP.Application.Features.Audit.Interfaces;

public sealed record AuditLogEntry(
    string Action,
    string EntityName,
    string? EntityId = null,
    object? OldValues = null,
    object? NewValues = null);

public interface IAuditService
{
    Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto);

    Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id);

    Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20);

    Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task LogAsync(
    string action,
    string entityName,
    string? entityId = null,
    object? oldValues = null,
    object? newValues = null,
    CancellationToken cancellationToken = default);

    async Task LogBatchAsync(
        IReadOnlyCollection<AuditLogEntry> entries,
        CancellationToken cancellationToken = default)
    {
        foreach (var entry in entries)
        {
            await LogAsync(
                entry.Action,
                entry.EntityName,
                entry.EntityId,
                entry.OldValues,
                entry.NewValues,
                cancellationToken);
        }
    }
}