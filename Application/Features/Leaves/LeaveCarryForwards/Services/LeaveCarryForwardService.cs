using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;

public class LeaveCarryForwardService : ILeaveCarryForwardService
{
    private readonly IApplicationDbContext _context;
    private readonly ILeaveCarryForwardQueries _queries;
    private readonly IAuditService _auditService;

    public LeaveCarryForwardService(
        IApplicationDbContext context,
        ILeaveCarryForwardQueries queries,
        IAuditService auditService)
    {
        _context = context;
        _queries = queries;
        _auditService = auditService;
    }


    // Get all carry-forward rows (read-only — never mutates status).
    public async Task<Result<List<CarryForwardDto>>> GetAllAsync(
        int? statusId,
        int? sourceYear,
        int? employeeId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _queries.GetAllAsync(
            statusId,
            sourceYear,
            employeeId,
            cancellationToken);

        return Result<List<CarryForwardDto>>.Succeeded(
            rows.Select(x => x.ToDto()).ToList());
    }


    // Get carry-forward row by id
    public async Task<Result<CarryForwardDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var row = await _queries.GetByIdAsync(
            id,
            cancellationToken);

        if (row == null)
            return Result<CarryForwardDto>.Failure(
                "Carry-forward not found");

        return Result<CarryForwardDto>.Succeeded(
            row.ToDto());
    }


    // Approve a single pending carry-forward row
    public async Task<Result<CarryForwardDto>> ApproveAsync(
        int id,
        ApproveCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var row = await _context.EmployeeLeaveCarryForwards
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);

        if (row == null)
            return Result<CarryForwardDto>.Failure(
                "Carry-forward not found");

        if (row.Status != CarryForwardStatus.Pending)
            return Result<CarryForwardDto>.Failure(
                "Only pending carry-forwards can be approved");

        var today = DateOnly.FromDateTime(
            DateTime.UtcNow.Date);

        if (row.ValidTo < today)
            return Result<CarryForwardDto>.Failure(
                "Carry-forward period has expired");

        var approvedDays = dto?.ApprovedDays ?? row.EligibleDays;

        if (approvedDays <= 0)
            return Result<CarryForwardDto>.Failure(
                "Approved days must be greater than zero");

        if (approvedDays > row.EligibleDays)
            return Result<CarryForwardDto>.Failure(
                "Approved days cannot exceed eligible days");



        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            row.Status = CarryForwardStatus.Approved;

            row.ApprovedDays = approvedDays;

            row.ApprovedByUserId = userId;

            row.ApprovedOn = DateTime.UtcNow;



            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Approve,
                nameof(EmployeeLeaveCarryForward),
                row.Id.ToString(),
                null,
                new
                {
                    row.EmployeeId,
                    row.LeaveType,
                    row.SourceYear,
                    row.EligibleDays,
                    row.Status,
                    row.ApprovedDays,
                    row.ApprovedByUserId,
                    row.ApprovedOn
                },
                cancellationToken);

            await transaction.CommitAsync(
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            return Result<CarryForwardDto>.Failure(
                "The carry-forward was modified by another operation. Please retry.");
        }
        catch
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            throw;
        }


        var approved = await _queries.GetByIdAsync(
            id,
            cancellationToken);

        return Result<CarryForwardDto>.Succeeded(
            approved!.ToDto());
    }


    // Approve many pending carry-forward rows in one all-or-nothing
    // operation. Every item is validated BEFORE any mutation so the
    // contract holds even where the provider's transaction rollback is a
    // no-op (EF InMemory).
    public async Task<Result<List<CarryForwardDto>>> BulkApproveAsync(
        BulkApproveCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (dto?.Items == null || dto.Items.Length == 0)
            return Result<List<CarryForwardDto>>.Failure(
                "Carry-forward items are required");



        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var rowsById =
                new Dictionary<int, EmployeeLeaveCarryForward>();

            var today = DateOnly.FromDateTime(
                DateTime.UtcNow.Date);


            // ===============================
            // Validate ALL items first
            // ===============================
            foreach (var item in dto.Items)
            {
                if (item == null || item.Id <= 0)
                    return await FailAsync(
                        transaction,
                        "Carry-forward id is required");

                if (!rowsById.TryGetValue(item.Id, out var row))
                {
                    row = await _context.EmployeeLeaveCarryForwards
                        .FirstOrDefaultAsync(
                            x => x.Id == item.Id,
                            cancellationToken);

                    if (row == null)
                        return await FailAsync(
                            transaction,
                            $"Carry-forward {item.Id} not found");

                    rowsById[item.Id] = row;
                }

                if (row.Status != CarryForwardStatus.Pending)
                    return await FailAsync(
                        transaction,
                        $"Carry-forward {item.Id} is not pending");

                if (row.ValidTo < today)
                    return await FailAsync(
                        transaction,
                        $"Carry-forward {item.Id} period has expired");

                var approvedDays =
                    item.ApprovedDays ?? row.EligibleDays;

                if (approvedDays <= 0)
                    return await FailAsync(
                        transaction,
                        $"Carry-forward {item.Id} approved days must be greater than zero");

                if (approvedDays > row.EligibleDays)
                    return await FailAsync(
                        transaction,
                        $"Carry-forward {item.Id} approved days cannot exceed eligible days");
            }


            // ===============================
            // Mutate ALL validated items
            // ===============================
            foreach (var item in dto.Items)
            {
                var row = rowsById[item.Id];

                row.Status = CarryForwardStatus.Approved;

                row.ApprovedDays =
                    item.ApprovedDays ?? row.EligibleDays;

                row.ApprovedByUserId = userId;

                row.ApprovedOn = DateTime.UtcNow;
            }



            await _context.SaveChangesAsync(
                cancellationToken);


            foreach (var item in dto.Items)
            {
                var row = rowsById[item.Id];

                await _auditService.LogAsync(
                    AuditActions.Approve,
                    nameof(EmployeeLeaveCarryForward),
                    row.Id.ToString(),
                    null,
                    new
                    {
                        row.EmployeeId,
                        row.LeaveType,
                        row.SourceYear,
                        row.EligibleDays,
                        row.Status,
                        row.ApprovedDays,
                        row.ApprovedByUserId,
                        row.ApprovedOn
                    },
                    cancellationToken);
            }

            await transaction.CommitAsync(
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            return Result<List<CarryForwardDto>>.Failure(
                "The carry-forward was modified by another operation. Please retry.");
        }
        catch
        {
            await transaction.RollbackAsync(
                CancellationToken.None);

            throw;
        }


        // Re-query with includes and return in request order.
        var approved = await _queries.GetByIdsAsync(
            dto.Items.Select(x => x.Id).Distinct().ToList(),
            cancellationToken);

        var approvedById = approved.ToDictionary(x => x.Id);

        var ordered = dto.Items
            .Select(x => approvedById[x.Id].ToDto())
            .ToList();

        return Result<List<CarryForwardDto>>.Succeeded(
            ordered);
    }


    // Reject a single pending carry-forward row
    public async Task<Result<CarryForwardDto>> RejectAsync(
        int id,
        RejectCarryForwardDto dto,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var row = await _context.EmployeeLeaveCarryForwards
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);

        if (row == null)
            return Result<CarryForwardDto>.Failure(
                "Carry-forward not found");

        if (row.Status != CarryForwardStatus.Pending)
            return Result<CarryForwardDto>.Failure(
                "Only pending carry-forwards can be rejected");

        var today = DateOnly.FromDateTime(
            DateTime.UtcNow.Date);

        if (row.ValidTo < today)
            return Result<CarryForwardDto>.Failure(
                "Carry-forward period has expired");

        if (string.IsNullOrWhiteSpace(dto?.RejectionReason))
        {
            return Result<CarryForwardDto>.Failure(
                "Rejection reason is required.");
        }


        row.Status = CarryForwardStatus.Rejected;

        row.RejectedByUserId = userId;

        row.RejectedOn = DateTime.UtcNow;

        row.RejectionReason = dto.RejectionReason;



        await _context.SaveChangesAsync(
            cancellationToken);

        await _auditService.LogAsync(
            AuditActions.Reject,
            nameof(EmployeeLeaveCarryForward),
            row.Id.ToString(),
            null,
            new
            {
                row.EmployeeId,
                row.LeaveType,
                row.SourceYear,
                row.Status,
                row.RejectedByUserId,
                row.RejectedOn,
                row.RejectionReason
            },
            cancellationToken);


        var rejected = await _queries.GetByIdAsync(
            id,
            cancellationToken);

        return Result<CarryForwardDto>.Succeeded(
            rejected!.ToDto());
    }



    // Roll back the (still unmutated) transaction and surface a failure.
    private static async Task<Result<List<CarryForwardDto>>> FailAsync(
        IDbContextTransaction transaction,
        string message)
    {
        await transaction.RollbackAsync(
            CancellationToken.None);

        return Result<List<CarryForwardDto>>.Failure(
            message);
    }
}
