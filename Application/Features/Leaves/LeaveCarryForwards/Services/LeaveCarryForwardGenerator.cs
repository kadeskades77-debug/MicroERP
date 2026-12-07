using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;

public class LeaveCarryForwardGenerator : ILeaveCarryForwardGenerator
{
    // Q7: SQL Server duplicate-key error numbers - 2601 (unique index)
    // and 2627 (unique constraint) on (EmployeeId, SourceYear, LeaveType).
    private const int UniqueIndexViolationNumber = 2601;

    private const int UniqueConstraintViolationNumber = 2627;

    private readonly IApplicationDbContext _context;

    public LeaveCarryForwardGenerator(IApplicationDbContext context)
    {
        _context = context;
    }


    // Idempotent pending-row ensure per (Employee, SourceYear, LeaveType).
    // eligibleDays == 0 means nothing to carry forward (no row, no error).
    // A duplicate-key race with a concurrent writer is absorbed as
    // success — only a failure that still leaves no row is rethrown.
    public async Task EnsurePendingAsync(
        int employeeId,
        LeaveType leaveType,
        int sourceYear,
        int eligibleDays,
        DateOnly validFrom,
        DateOnly validTo,
        CancellationToken cancellationToken = default)
    {
        if (eligibleDays < 0)
            throw new ArgumentException(
                "Eligible days cannot be negative.",
                nameof(eligibleDays));


        if (eligibleDays == 0)
            return;


        if (await ExistsAsync(
                employeeId, leaveType, sourceYear, cancellationToken))
            return;



        var row = new EmployeeLeaveCarryForward
        {
            EmployeeId = employeeId,

            LeaveType = leaveType,

            SourceYear = sourceYear,

            EligibleDays = eligibleDays,

            Status = CarryForwardStatus.Pending,

            ValidFrom = validFrom,

            ValidTo = validTo
        };


        _context.EmployeeLeaveCarryForwards.Add(row);

        try
        {
            await _context.SaveChangesAsync(
                cancellationToken);

            return;
        }
        catch (DbUpdateException ex)
            when (IsDuplicateKeyViolation(ex))
        {
            // A concurrent writer won the unique-key race. The failed
            // save never reached the store, so removing the Added entity
            // simply detaches it.
            _context.EmployeeLeaveCarryForwards.Remove(row);
        }


        if (await ExistsAsync(
                employeeId, leaveType, sourceYear, cancellationToken))
            return;



        // Single retry — only the rows that are still missing are saved.
        _context.EmployeeLeaveCarryForwards.Add(row);

        try
        {
            await _context.SaveChangesAsync(
                cancellationToken);
        }
        catch (DbUpdateException ex)
            when (IsDuplicateKeyViolation(ex))
        {
            _context.EmployeeLeaveCarryForwards.Remove(row);

            if (await ExistsAsync(
                    employeeId, leaveType, sourceYear, cancellationToken))
                return;

            throw;
        }
    }


    private async Task<bool> ExistsAsync(
        int employeeId,
        LeaveType leaveType,
        int sourceYear,
        CancellationToken cancellationToken)
    {
        return await _context.EmployeeLeaveCarryForwards
            .AnyAsync(
                x =>
                    x.EmployeeId == employeeId &&
                    x.LeaveType == leaveType &&
                    x.SourceYear == sourceYear,
                cancellationToken);
    }


    // Walks the exception chain for the SQL Server duplicate-key error
    // numbers (same pattern as LeaveBalanceGeneratorService).
    // Unrelated database errors do not match and propagate normally.
    private static bool IsDuplicateKeyViolation(
        Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                (sqlException.Number == UniqueIndexViolationNumber ||
                 sqlException.Number == UniqueConstraintViolationNumber))
            {
                return true;
            }
        }

        return false;
    }
}
