using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaves.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.CarryForwardTests;

// Q7 (Agent 2): minimal doubles so EmployeeLeaveService can be built
// directly in tests (same shape as the Agent 4 doubles used by other
// windows' test projects — implemented here, foreign files untouched).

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

    // Includes mirror the production query so LeaveDto's
    // Employee.User.FullName projection cannot NRE.
    public Task<EmployeeLeave?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_context.EmployeeLeaves
            .Include(x => x.Employee)
                .ThenInclude(x => x.User)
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

internal sealed class StubFileStorageService : IFileStorageService
{
    public Task<Result<string>> SaveFileAsync(
        IFormFile file,
        string folder,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<string>.Failure("not used"));

    public Task<Result> DeleteFileAsync(
        string filePath,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Succeeded());

    public Task<Result<FileStreamResult>> GetFileAsync(
        string filePath,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<FileStreamResult>.Failure("not used"));
}

internal sealed class StubNotificationService : INotificationService
{
    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default) =>
        Task.FromResult(Result<NotificationDto>.Succeeded(new NotificationDto()));

    public Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());

    public Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());
}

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
