using MicroERP.Application.Common.Exceptions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Leaves.LeavePolicies.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;

public class LeaveBalanceGeneratorService : ILeaveBalanceGenerator
{
    // Q9: SQL Server duplicate-key error numbers - 2601 (unique index)
    // and 2627 (unique constraint) on (EmployeeId, Year, LeaveType).
    private const int UniqueIndexViolationNumber = 2601;

    private const int UniqueConstraintViolationNumber = 2627;

    // Q9/Q10: a duplicate-key race is recovered by re-checking which rows
    // are missing and retrying; this bounds the number of save attempts so
    // a pathological race can never loop forever.
    private const int MaxSaveAttempts = 3;

    private readonly IApplicationDbContext _context;

    private readonly ILeavePolicyService _leavePolicyService;

    private readonly ILeaveBalanceGenerationLock _generationLock;

    private readonly ILogger<LeaveBalanceGeneratorService> _logger;

    public LeaveBalanceGeneratorService(
        IApplicationDbContext context,
        ILeavePolicyService leavePolicyService,
        ILeaveBalanceGenerationLock generationLock,
        ILogger<LeaveBalanceGeneratorService> logger)
    {
        _context = context;
        _leavePolicyService = leavePolicyService;
        _generationLock = generationLock;
        _logger = logger;
    }


    // Generate leave balances for a single employee.
    // Q11: this per-employee entry point deliberately does NOT take the
    // in-process generation lock - callers invoke it inside their own
    // transactions (employee creation, hiring, lazy balance lookup). It is
    // protected by the database unique index plus the benign duplicate-key
    // handling below.
    public async Task GenerateForEmployeeAsync(
    int employeeId,
    int year,
    CancellationToken cancellationToken = default)
    {
        var employee = await _context.Employees
            .FirstOrDefaultAsync(
                x => x.Id == employeeId,
                cancellationToken);


        if (employee == null)
            throw new Exception("Employee not found");



        // الموظف لم يكن موظفاً في هذه السنة
        if (employee.HireDate.Year > year)
            return;



        // Q15: policies are read through ILeavePolicyService (active only),
        // never directly through this service's DbContext.
        var policyResult = await _leavePolicyService
            .GetActiveForGenerationAsync(cancellationToken);


        if (!policyResult.Success || policyResult.Data is null)
            throw new BusinessException(
                string.IsNullOrWhiteSpace(policyResult.Message)
                    ? "Failed to load active leave policies for balance generation."
                    : policyResult.Message);


        var activePolicies = policyResult.Data
            .Where(x => x.RequiresBalance)
            .ToList();



        // Q9/Q12: one SaveChanges keeps per-employee atomicity. If a
        // concurrent writer wins the (EmployeeId, Year, LeaveType) race,
        // the failed transaction rolls back; the pending inserts are
        // detached and only the rows that are still missing are retried -
        // an expected duplicate is never surfaced as an unhandled failure.
        for (var attempt = 1; ; attempt++)
        {
            var pending = new List<EmployeeLeaveBalance>();


            foreach (var policy in activePolicies)
            {
                var leaveType = (LeaveType)policy.LeaveTypeId;


                // Q10: idempotency per (Employee, Year, LeaveType) -
                // existing rows are skipped and never modified.
                var exists = await _context.EmployeeLeaveBalances
                    .AnyAsync(
                        x =>
                            x.EmployeeId == employeeId &&
                            x.Year == year &&
                            x.LeaveType == leaveType,
                        cancellationToken);



                if (exists)
                    continue;



                pending.Add(new EmployeeLeaveBalance
                {
                    EmployeeId = employeeId,

                    Year = year,

                    LeaveType = leaveType,

                    TotalDays =
                        CalculateTotalDays(
                            employee.HireDate,
                            year,
                            leaveType,
                            policy),

                    // Q6: new rows always start with UsedDays = 0.
                    UsedDays = 0
                });
            }



            if (pending.Count == 0)
                return;



            _context.EmployeeLeaveBalances.AddRange(pending);


            try
            {
                await _context.SaveChangesAsync(
                    cancellationToken);

                return;
            }
            catch (DbUpdateException ex)
                when (attempt < MaxSaveAttempts &&
                      IsDuplicateKeyViolation(ex))
            {
                _logger.LogWarning(
                    ex,
                    "Duplicate leave balance race for employee {EmployeeId} year {Year}; retrying with only the missing rows.",
                    employeeId,
                    year);


                // The failed save rolled back, so the tracked inserts were
                // never persisted. Removing an Added entity detaches it.
                foreach (var entity in pending)
                    _context.EmployeeLeaveBalances.Remove(entity);
            }
        }
    }


    // Generate leave balances for all active employees.
    // Q11: both bulk public entries acquire the in-process lock exactly once
    // and delegate to the unlocked core, so GenerateForYearAsync ->
    // core -> per-employee never self-deadlocks.
    public async Task GenerateForAllEmployeesAsync(int year,
        CancellationToken cancellationToken = default)
    {
        using (await _generationLock.AcquireAsync(cancellationToken))
        {
            await GenerateForAllEmployeesCoreAsync(
                year,
                cancellationToken);
        }
    }

    // Generate leave balances for a specific year.
    // Q6/Q10: the year-level all-or-nothing gate was removed - every active
    // employee is always processed and the per-row existence check makes
    // reruns idempotent, so interrupted/partial runs are completed on the
    // next execution. The job still passes only the current year (no
    // historical backfill).
    public async Task GenerateForYearAsync(int year,
        CancellationToken cancellationToken = default)
    {
        using (await _generationLock.AcquireAsync(cancellationToken))
        {
            await GenerateForAllEmployeesCoreAsync(
                year,
                cancellationToken);
        }
    }


    private async Task GenerateForAllEmployeesCoreAsync(
        int year,
        CancellationToken cancellationToken)
    {
        var employeeIds = await _context.Employees
            .Where(x => x.IsActive)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);


        foreach (var employeeId in employeeIds)
        {
            cancellationToken.ThrowIfCancellationRequested();


            try
            {
                await GenerateForEmployeeAsync(
                    employeeId,
                    year,
                    cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Q14: a single failing employee must not abort the whole
                // year run. The failure is logged and the next scheduled
                // run fills the missing rows via per-row idempotency (Q10).
                _logger.LogError(
                    ex,
                    "Leave balance generation failed for employee {EmployeeId} in year {Year}.",
                    employeeId,
                    year);
            }
        }
    }


    // Q2-Q5: proration semantics are FROZEN - month-inclusive remaining
    // months, MidpointRounding.AwayFromZero, Math.Min clamp to
    // MaximumDaysPerYear, Emergency at full annual entitlement. Do not
    // change this calculation.
    private static int CalculateTotalDays(
        DateTime hireDate,
        int year,
        LeaveType leaveType,
        LeavePolicyDto policy)
    {
        int totalDays;



        // موظف موجود قبل بداية السنة
        if (hireDate.Year < year)
        {
            totalDays =
                policy.MaximumDaysPerYear;
        }


        // موظف تم توظيفه خلال نفس السنة
        else
        {
            var remainingMonths =
                12 - hireDate.Month + 1;



            // الإجازات الشهرية
            // Annual = 2.5 لكل شهر
            // Sick = 2 لكل شهر
            if (leaveType == LeaveType.Annual ||
                leaveType == LeaveType.Sick)
            {
                totalDays =
                    (int)Math.Round(
                        remainingMonths * policy.DaysPerMonth,
                        MidpointRounding.AwayFromZero);
            }


            // Emergency ثابت حسب البوليسي
            else
            {
                totalDays =
                    policy.MaximumDaysPerYear;
            }
        }



        // منع تجاوز الحد الأعلى في البوليسي
        totalDays =
            Math.Min(
                totalDays,
                policy.MaximumDaysPerYear);


        return totalDays;
    }


    // Q9: walks the exception chain for the SQL Server duplicate-key error
    // numbers (same pattern as HiringService's trigger-rejection check).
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
