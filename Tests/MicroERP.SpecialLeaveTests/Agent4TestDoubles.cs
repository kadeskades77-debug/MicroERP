using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaves.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.Extensions.Logging;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Agent 4 Q5: captures LogError entries (structured recording — the
/// "failures recorded independently" half of Q5; no throw by default).
/// </summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(string Message, Exception? Exception)> Errors { get; } = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (logLevel >= LogLevel.Error)
        {
            Errors.Add((formatter(state, exception), exception));
        }
    }
}

/// <summary>
/// Agent 4 Q5: audit double that records calls by default (so existing
/// tests keep passing) and can be switched to THROW for independence
/// tests. <see cref="OnLogged"/> runs at invocation time (before the
/// throw switch) so tests can capture transaction state as audit runs.
/// </summary>
internal sealed class RecordingAuditService : IAuditService
{
    public List<(string Action, string EntityName, string? EntityId, object? NewValues)>
        Entries { get; } = new();

    public Exception? ThrowOnLog { get; set; }

    public Action? OnLogged { get; set; }

    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default)
    {
        OnLogged?.Invoke();

        if (ThrowOnLog is not null)
        {
            throw ThrowOnLog;
        }

        Entries.Add((action, entityName, entityId, newValues));

        return Task.CompletedTask;
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto) => throw new NotSupportedException();

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
        throw new NotSupportedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20) => throw new NotSupportedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>
/// Agent 4 Q5: notification double whose CreateAsync always throws
/// (default StubNotificationService behavior stays unchanged).
/// </summary>
internal sealed class ThrowingNotificationService : INotificationService
{
    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default) =>
        throw new InvalidOperationException(
            "notification backend unavailable");

    public Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default) =>
        throw new NotSupportedException();
}

/// <summary>
/// Q13 test double: regular-leave queries over the shared context —
/// overlap returns false (controlled fixture), GetById reads the store so
/// a created leave resolves for the result projection.
/// </summary>
internal sealed class StubEmployeeLeaveQueries : IEmployeeLeaveQueries
{
    private readonly ApplicationDbContext _context;

    public StubEmployeeLeaveQueries(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<List<EmployeeLeave>> GetAllAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_context.EmployeeLeaves.ToList());

    public Task<EmployeeLeave?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_context.EmployeeLeaves
            .FirstOrDefault(x => x.Id == id));

    public Task<List<EmployeeLeave>> GetByEmployeeIdAsync(
        int employeeId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_context.EmployeeLeaves
            .Where(x => x.EmployeeId == employeeId)
            .ToList());

    public Task<bool> ExistsAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_context.EmployeeLeaves.Any(x => x.Id == id));

    public Task<bool> HasOverlappingLeaveAsync(
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        int? excludeLeaveId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}

/// <summary>Q13 test double: no-op balance generator.</summary>
internal sealed class StubLeaveBalanceGenerator : ILeaveBalanceGenerator
{
    public Task GenerateForEmployeeAsync(
        int employeeId,
        int year,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task GenerateForAllEmployeesAsync(
        int year,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task GenerateForYearAsync(
        int year,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>Q13 test double: no approver notification routing.</summary>
internal sealed class StubNotificationRecipientResolver
    : INotificationRecipientResolver
{
    public Task<string?> ResolveAdministrativeRecipientAsync(
        int affectedEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public Task<string?> ResolveTicketRecipientAsync(
        int? assignedToEmployeeId,
        int? assignedDepartmentId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
