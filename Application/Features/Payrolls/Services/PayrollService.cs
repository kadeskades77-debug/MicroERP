
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using static MicroERP.Application.Authorization.Permissions.HRPermissions;
using EmployeeEntity = MicroERP.Domin.Entities.Employees.Employee;
using EmployeeBankAccountEntity = MicroERP.Domin.Entities.Payrolls.EmployeeBankAccount;
using Payroll = MicroERP.Domin.Entities.Payrolls.Payroll;

namespace MicroERP.Application.Features.Payrolls.Services
{
    public class PayrollService : IPayrollService
    {
        private readonly IApplicationDbContext _context;
        private readonly IPayrollCalculator _calculator;
        private readonly IAttendancePayrollCalculator _attendancePayrollCalculator;
        private readonly IUnpaidLeavePayrollCalculator  _unpaidLeavePayrollCalculator;
        private readonly IAuditService  _auditService;
        private readonly IOvertimeCalculationService _calculationService;
        private readonly ILogger<PayrollService>? _logger;

        // P2 Stage 2 - exact audit action for Draft Recovery
        // (success and rejected-attempt records share this name).
        private const string RecoverDraftsAuditAction =
            "Recover Payroll Drafts";

        // Independent bounded token for best-effort failure audits
        // written after cancellation: never reuse an already-cancelled
        // request token, and never wait unbounded during teardown.
        private static readonly TimeSpan FailureAuditTimeout =
            TimeSpan.FromSeconds(5);

        public PayrollService(IApplicationDbContext context, IPayrollCalculator calculator, IAttendancePayrollCalculator attendancePayrollCalculator, IUnpaidLeavePayrollCalculator unpaidLeavePayrollCalculator, IAuditService auditService, IOvertimeCalculationService calculationService, ILogger<PayrollService>? logger = null)
        {
            _context = context;
            _calculator = calculator;
            _attendancePayrollCalculator = attendancePayrollCalculator;
            _unpaidLeavePayrollCalculator = unpaidLeavePayrollCalculator;
            _auditService = auditService;
            _calculationService = calculationService;
            _logger = logger;
        }



        public async Task<Result<PayrollPeriodDto>> CreatePeriodAsync(
            CreatePayrollPeriodDto dto,
            CancellationToken cancellationToken)
        {

            var hasStartDate = dto.StartDate.HasValue;
            var hasEndDate = dto.EndDate.HasValue;


            if (hasStartDate != hasEndDate)
            {
                return Result<PayrollPeriodDto>
                    .Failure("StartDate and EndDate must both be provided or both be omitted.");
            }


            if (hasStartDate &&
                dto.StartDate!.Value > dto.EndDate!.Value)
            {
                return Result<PayrollPeriodDto>
                    .Failure("StartDate must be on or before EndDate.");
            }


            var exists = await _context.PayrollPeriods
                .AnyAsync(x =>
                    x.Year == dto.Year &&
                    x.Month == dto.Month,
                    cancellationToken);


            if (exists)
            {
                return Result<PayrollPeriodDto>
                    .Failure("Payroll period already exists");
            }


            DateOnly start;
            DateOnly end;


            if (hasStartDate && hasEndDate)
            {
                start = dto.StartDate!.Value;
                end = dto.EndDate!.Value;
            }
            else
            {
                start = new DateOnly(
                    dto.Year,
                    dto.Month,
                    1);


                end = start
                    .AddMonths(1)
                    .AddDays(-1);
            }



            var period = new PayrollPeriod
            {
                Year = dto.Year,
                Month = dto.Month,
                StartDate = start,
                EndDate = end,
                Status = PayrollPeriodStatus.Open
            };


            await _context.PayrollPeriods.AddAsync(
                period,
                cancellationToken);


            await _context.SaveChangesAsync(
                cancellationToken);



            var newValues = new
            {
                period.Year,
                period.Month,
                period.StartDate,
                period.EndDate,
                period.Status
            };


            await _auditService.LogAsync(
                "Create",
                "PayrollPeriod",
                period.Id.ToString(),
                null,
                newValues);


            return Result<PayrollPeriodDto>.Succeeded(
                new PayrollPeriodDto
                {
                    Id = period.Id,
                    Year = period.Year,
                    Month = period.Month,
                    StartDate = period.StartDate,
                    EndDate = period.EndDate,
                    Status = period.Status
                });
        }

        public async Task<Result> UpdatePeriodAsync(int id,
         UpdatePayrollPeriodDto dto,
         CancellationToken cancellationToken = default)
        {
            var period =
                await _context.PayrollPeriods
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);


            if (period == null)
            {
                return Result.Failure(
                    "Payroll period not found.");
            }



            if (period.Status == PayrollPeriodStatus.Closed)
            {
                return Result.Failure(
                    "Closed payroll period cannot be updated.");
            }



            var oldValues = new
            {
                period.Year,
                period.Month,
                period.StartDate,
                period.EndDate,
                period.Status
            };



            if (dto.StartDate.HasValue)
            {
                period.StartDate =
                    dto.StartDate.Value;
            }


            if (dto.EndDate.HasValue)
            {
                period.EndDate =
                    dto.EndDate.Value;
            }



            if (period.EndDate < period.StartDate)
            {
                return Result.Failure(
                    "End date cannot be before start date.");
            }



            var newValues = new
            {
                period.Year,
                period.Month,
                period.StartDate,
                period.EndDate,
                period.Status
            };

            await _auditService.LogAsync(
               "Update",
               "PayrollPeriod",
               period.Id.ToString(),
               oldValues,
               newValues);

            await _context.SaveChangesAsync(
                cancellationToken);



           



            return Result.Succeeded(
                "Payroll period updated successfully.");
        }

        public async Task<Result> DeletePeriodAsync(int id,
        CancellationToken cancellationToken = default)
        {
            var period =
                await _context.PayrollPeriods
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);



            if (period == null)
            {
                return Result.Failure(
                    "Payroll period not found.");
            }



            if (period.Status != PayrollPeriodStatus.Open)
            {
                return Result.Failure(
                    "Only Open payroll periods can be deleted.");
            }



            var hasPayrolls =
                await _context.Payrolls
                .AnyAsync(
                    x => x.PayrollPeriodId == id,
                    cancellationToken);



            if (hasPayrolls)
            {
                return Result.Failure(
                    "Payroll period contains payroll records and cannot be deleted.");
            }



            var oldValues = new
            {
                period.Year,
                period.Month,
                period.StartDate,
                period.EndDate,
                period.Status
            };



            period.IsDeleted = true;

            period.IsActive = false;



            await _context.SaveChangesAsync(
                cancellationToken);



            await _auditService.LogAsync(
                "Delete",
                "PayrollPeriod",
                period.Id.ToString(),
                oldValues,
                null);



            return Result.Succeeded(
                "Payroll period deleted successfully.");
        }

        // =========================================================
        // Generate / Regenerate (P1 + P2 + concurrency hardening)
        //
        // Lock protocol - identical order to ClosePeriodAsync and
        // Draft Recovery (Period -> Payrolls, never reversed, so no
        // deadlock cycle between the three participants):
        //   1. period-row UPDLOCK + HOLDLOCK via
        //      PayrollStatusLock.ReadPeriodAsync(forUpdate: true) -
        //      the FIRST lock acquisition in the transaction;
        //   2. period revalidation UNDER that lock (exists / not
        //      Closed / dates valid);
        //   3. period-wide Payroll UPDLOCK + HOLDLOCK via
        //      PayrollStatusLock.ReadAsync(forUpdate: true);
        //   4. authoritative operation mode derived EXACTLY ONCE
        //      from those locked records (0 => Generate,
        //      >= 1 => Regenerate) - server side only, never
        //      supplied by the client.
        //
        // The only phase-1 check is the definitive not-found
        // preflight: a nonexistent period has zero Payroll records
        // by definition, so its mode-specific audit records the
        // factually correct Generate mode, preserves HTTP 404
        // without opening a transaction, and cannot become stale.
        // Every decision about mutable state (period status, dates,
        // deadline, Payroll records, employees, input) runs inside
        // the transaction against the protected state.
        //
        // Checks run in the approved reason precedence order
        // (404 -> 409 closed -> 400 dates -> 400 mode deadline
        // -> 409 blocking statuses -> 422 no active employees
        // -> 400 invalid input). The mode-specific deadline is
        // evaluated only under lock, with the authoritative mode.
        //
        // Exactly ONE rejected-attempt audit per rejected request:
        // the phase-1 not-found preflight audits before any
        // transaction; every in-transaction rejection audits AFTER
        // the rolled back transaction was disposed, in its own
        // implicit transaction, carrying the authoritative mode
        // captured under lock - never a pre-transaction reading.
        // The success audit commits together with the Payroll
        // mutation in the same transaction.
        // =========================================================
        public async Task<Result> GeneratePayrollAsync(int payrollPeriodId,
        CancellationToken cancellationToken)
        {
            // Captured under lock inside the strategy lambda; read by
            // the single post-transaction rejected-audit write below
            // and by the outer technical-failure catch.
            // Defaults cover the not-found preflight path (which
            // audits before any transaction) and an unexpected
            // exception before the capture point.
            PayrollPeriod? auditedPeriod = null;
            var auditedMode = PayrollGenerationMode.Generate;

            try
            {
                // ---------------------------------------------------------
                // Phase 1 - definitive not-found preflight only.
                //
                // Safe as an optimization: it makes no decision about
                // mutable period status, Payroll records, operation mode
                // or deadline - only existence. A nonexistent period
                // cannot have Payroll records, so mode Generate is
                // factually correct for its audit, and HTTP 404 is
                // preserved without opening a transaction.
                // ---------------------------------------------------------

                var period =
                    await _context.PayrollPeriods
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            x => x.Id == payrollPeriodId,
                            cancellationToken);

                if (period is null)
                {
                    var notFound = Result.Failure(
                        PayrollGenerationReasons.PeriodNotFound);

                    await WriteRejectedAuditAsync(
                        payrollPeriodId,
                        null,
                        PayrollGenerationMode.Generate,
                        notFound,
                        cancellationToken);

                    return notFound;
                }

                var salaryComponents =
                    await _context.SalaryComponents
                        .AsNoTracking()
                        .ToDictionaryAsync(
                            x => x.Id,
                            cancellationToken);


                // ---------------------------------------------------------
                // Transactional core
                //
                // Lock order identical to ClosePeriodAsync and Draft
                // Recovery: period-row UPDLOCK first, then the
                // period-wide Payroll UPDLOCK. Every decision about
                // mutable state (period status, dates, deadline,
                // Payroll records, employees, input) runs inside this
                // transaction against the protected state; all-or-nothing
                // rollback + ChangeTracker cleanup.
                // ---------------------------------------------------------

                var strategy =
                    _context.Database.CreateExecutionStrategy();

                var outcome = await strategy.ExecuteAsync(
                async () =>
                {
                    await using var transaction =
                        await _context.Database
                            .BeginTransactionAsync(
                                cancellationToken);

                    try
                    {
                        // ---------------------------------------------
                        // Lock 1 (FIRST): the PayrollPeriod row - the
                        // same period-row lock ClosePeriodAsync and
                        // Draft Recovery take, so all three
                        // participants serialize on the period status
                        // transition in one consistent order.
                        // ---------------------------------------------
                        var lockedPeriodRow =
                            await PayrollStatusLock.ReadPeriodAsync(
                                _context,
                                payrollPeriodId,
                                forUpdate: true,
                                cancellationToken);

                        // ---------------------------------------------
                        // Period revalidation UNDER the period lock,
                        // in approved precedence (exists -> Closed ->
                        // dates). Captured rather than returned so
                        // the authoritative mode below can be
                        // recorded for its rejected audit - exactly
                        // one audit, with the correct mode, per
                        // rejected request.
                        // ---------------------------------------------
                        Result? periodFailure = null;
                        PayrollPeriod? protectedPeriod = null;

                        if (lockedPeriodRow is null)
                        {
                            periodFailure = Result.Failure(
                                PayrollGenerationReasons.PeriodNotFound);
                        }
                        else
                        {
                            // The locked row is taken first for
                            // protection; the tracked entity read
                            // under the same lock supplies
                            // StartDate/EndDate - the same pattern
                            // ClosePeriodAsync uses.
                            protectedPeriod =
                                await _context.PayrollPeriods
                                    .FirstOrDefaultAsync(
                                        x => x.Id == payrollPeriodId,
                                        cancellationToken);

                            if (protectedPeriod is null)
                            {
                                periodFailure = Result.Failure(
                                    PayrollGenerationReasons.PeriodNotFound);
                            }
                            else if (protectedPeriod.Status ==
                                PayrollPeriodStatus.Closed)
                            {
                                periodFailure = Result.Failure(
                                    PayrollGenerationReasons.PeriodClosed);
                            }
                            else if (protectedPeriod.StartDate >
                                protectedPeriod.EndDate)
                            {
                                periodFailure = Result.Failure(
                                    PayrollGenerationReasons.InvalidDates);
                            }
                        }

                        // ---------------------------------------------
                        // Lock 2: the period-wide Payroll rows - never
                        // before the period lock (same order as Close
                        // and Draft Recovery, so no deadlock cycle).
                        // ---------------------------------------------
                        var lockedPayrolls =
                            await PayrollStatusLock.ReadAsync(
                                _context,
                                payrollPeriodId,
                                forUpdate: true,
                                cancellationToken);

                        // ---------------------------------------------
                        // Authoritative operation mode - derived
                        // EXACTLY ONCE from the locked period-wide
                        // record count. A concurrent initial
                        // Generate that committed first makes this
                        // request observe its records and become
                        // Regenerate.
                        // ---------------------------------------------
                        var mode =
                            lockedPayrolls.Count > 0
                                ? PayrollGenerationMode.Regenerate
                                : PayrollGenerationMode.Generate;

                        auditedPeriod = protectedPeriod;
                        auditedMode = mode;

                        if (periodFailure is not null)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return periodFailure;
                        }

                        // ---------------------------------------------
                        // Mode-specific deadline - evaluated ONLY
                        // here, under lock, with the authoritative
                        // mode:
                        //   Generate   - through the 5th of the
                        //                month following the period,
                        //                inclusive;
                        //   Regenerate - through the last day of
                        //                that following month,
                        //                inclusive;
                        // both until 23:59:59.9999999 Asia/Aden. A
                        // zero-record period past its Generate
                        // deadline stays mode Generate and is
                        // rejected - never reinterpreted as
                        // Regenerate.
                        // ---------------------------------------------
                        if (PayrollGenerationDeadlines.IsPassed(
                            protectedPeriod!.Year,
                            protectedPeriod.Month,
                            mode,
                            DateTime.UtcNow))
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return Result.Failure(
                                PayrollGenerationDeadlines.DeadlineReason(
                                    mode));
                        }

                        // In-transaction status revalidation: every
                        // locked record must be Calculated (409),
                        // running after the deadline (400) so the
                        // in-transaction reason precedence stays
                        // 400 -> 409 -> 422 -> 400.
                        var lockedStatusFailure =
                            ValidateExistingPayrollStatuses(
                                lockedPayrolls);

                        if (lockedStatusFailure is not null)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return lockedStatusFailure;
                        }

                        var lockedEmployees =
                            await _context.Employees
                                .Where(x => x.IsActive)
                                .ToListAsync(
                                    cancellationToken);

                        if (lockedEmployees.Count == 0)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return Result.Failure(
                                PayrollGenerationReasons
                                    .NoActiveEmployees);
                        }

                        var lockedFailure =
                            await ValidateGenerationAsync(
                                protectedPeriod,
                                lockedEmployees,
                                cancellationToken);

                        if (lockedFailure is not null)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return lockedFailure;
                        }

                        var result =
                            await GenerateInsideTransactionAsync(
                                protectedPeriod,
                                payrollPeriodId,
                                lockedEmployees,
                                lockedPayrolls,
                                salaryComponents,
                                mode,
                                cancellationToken);

                        if (!result.Success)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            return result;
                        }

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        await transaction.CommitAsync(
                            cancellationToken);

                        return result;
                    }
                    catch
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);
                        _context.ClearChangeTracker();

                        throw;
                    }
                });

            // Exactly one rejected-attempt audit per rejected
            // request, written only AFTER the strategy lambda
            // returned - i.e. after the await using scope disposed
            // the rolled back transaction - so it commits in its OWN
            // implicit transaction and survives the rollback. It
            // carries the authoritative mode and period captured
            // under lock, never a pre-transaction reading, and the
            // mutation's atomicity, locking, revalidation and
            // ChangeTracker cleanup are untouched.
            if (!outcome.Success)
            {
                await WriteRejectedAuditAsync(
                    payrollPeriodId,
                    auditedPeriod,
                    auditedMode,
                    outcome,
                    cancellationToken);
            }

            return outcome;
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Client-request abort: preserve existing propagation.
                // Never classified as a technical Failed operation and
                // never audited with the already-cancelled request token.
                throw;
            }
            catch (Exception ex)
            {
                // In-transaction failures already rolled back and
                // cleared ChangeTracker state in the inner catch;
                // preflight failures never opened a transaction.
                // Exactly one Failed audit per exception (this outer
                // catch only - the inner catch rethrows without
                // auditing).
                await WriteTechnicalFailureAuditAsync(
                    payrollPeriodId,
                    auditedPeriod,
                    auditedMode,
                    ex);

                throw;
            }
        }

        // =========================================================
        // Single transaction body. Assumes the period revalidation,
        // the authoritative mode derivation and the status gate
        // already passed under the Period -> Payrolls lock order.
        // =========================================================
        private async Task<Result> GenerateInsideTransactionAsync(
        PayrollPeriod period,
        int payrollPeriodId,
        IReadOnlyList<EmployeeEntity> employees,
        IReadOnlyList<PayrollStatusLock.PayrollStatusRow> existingPayrolls,
        IReadOnlyDictionary<int, SalaryComponent> salaryComponents,
        PayrollGenerationMode mode,
        CancellationToken cancellationToken)
        {

            var generatedCount = 0;
            var replacedCount = 0;
            var skippedCount = 0;

            // Counter semantics (preserved from the pre-P2 baseline):
            //   generatedCount = rows written by this run - first-time
            //     creations AND recalculated rows - matching the
            //     message word "Generated:"  (so replacedCount is a
            //     subset of generatedCount);
            //   replacedCount = written rows that replaced an existing
            //     row;
            //   skippedCount = rule D owners left untouched.
            // The success audit payload exposes generatedCount under
            // the approved contract field name CreatedCount.

            // Prior status snapshot for the success audit payload.
            // For Regenerate every prior record is Calculated (the
            // status gate guarantees it); for Generate all counts are
            // zero because no record existed.
            var priorCalculatedCount = existingPayrolls.Count(x =>
                (PayrollStatus)x.Status == PayrollStatus.Calculated);
            var priorDraftCount = existingPayrolls.Count(x =>
                (PayrollStatus)x.Status == PayrollStatus.Draft);
            var priorApprovedCount = existingPayrolls.Count(x =>
                (PayrollStatus)x.Status == PayrollStatus.Approved);
            var priorPaidCount = existingPayrolls.Count(x =>
                (PayrollStatus)x.Status == PayrollStatus.Paid);


            var overtimeLinks =
     new List<OvertimePayrollItemLink>();

            var appliedAdjustments =
                new List<PayrollAdjustment>();

            var appliedLoanInstallments =
                new List<EmployeeLoanInstallment>();

            foreach (var employee in employees)
            {
                // =========================================================
                // Employee Salary Components
                //
                // P2 rule D: an active employee with no active salary
                // component is SKIPPED and counted only in SkippedCount
                // - never classified as invalid input. Nothing about
                // the employee is validated or mutated past this point.
                // =========================================================

                var employeeComponents =
                    await GetEmployeeComponentsAsync(
                        employee.Id,
                        period.StartDate,
                        period.EndDate,
                        cancellationToken);


                if (!employeeComponents.Any())
                {
                    skippedCount++;
                    continue;
                }


                // =========================================================
                // Bank Account Validation (invalid input -> whole
                // operation rejected before this employee's row is
                // touched).
                // =========================================================

                var bankAccount =
                    await GetPrimaryBankAccountAsync(
                        employee.Id,
                        cancellationToken);

                var bankFailure =
                    ValidateBankAccount(
                        employee.Id,
                        bankAccount);

                if (bankFailure is not null)
                {
                    return bankFailure;
                }

                if (bankAccount is null)
                {
                    return Result.Failure(
                        $"Employee '{employee.Id}' does not have " +
                        "an active primary bank account.");
                }


                // =========================================================
                // Existing Payroll (Regenerate)
                // =========================================================

                var existingPayroll =
                    await _context.Payrolls
                        .Include(x => x.PayrollItems)
                        .FirstOrDefaultAsync(
                            x =>
                                x.EmployeeId == employee.Id &&
                                x.PayrollPeriodId ==
                                    payrollPeriodId,
                            cancellationToken);


                if (existingPayroll != null)
                {
                    // Unreachable: the status gate rejects the whole
                    // period before any row is touched. Kept as the
                    // P1 defensive guard.
                    if (existingPayroll.Status == PayrollStatus.Paid)
                    {
                        return Result.Failure(
                            $"Cannot regenerate a paid payroll for " +
                            $"employee '{employee.Id}'.");
                    }

                    await ResetPayrollAsync(
                        existingPayroll,
                        period,
                        cancellationToken);

                    replacedCount++;
                }


                // =========================================================
                // Base Payroll Calculation
                // =========================================================

                var calculation =
                    _calculator.Calculate(
                        employeeComponents);


                // =========================================================
                // Attendance
                // =========================================================

                await ApplyAttendanceAsync(
                    calculation,
                    employee.Id,
                    period,
                    salaryComponents,
                    cancellationToken);


                // =========================================================
                // Suspended Loans
                // =========================================================

                var skippedLoanInstallments =
                    await SkipSuspendedLoanInstallmentsAsync(
                        employee.Id,
                        payrollPeriodId,
                        cancellationToken);


                // =========================================================
                // Active Loans
                // =========================================================

                var employeeLoanInstallments =
                 await ApplyLoanInstallmentsAsync(
                     employee.Id,
                     payrollPeriodId,
                     cancellationToken);

                appliedLoanInstallments.AddRange(
                    employeeLoanInstallments);


                // =========================================================
                // Adjustments
                // =========================================================

                var employeeAdjustments =
                    await ApplyAdjustmentsAsync(
                        calculation,
                        employee.Id,
                        payrollPeriodId,
                        employeeLoanInstallments,
                        cancellationToken);


                appliedAdjustments.AddRange(
                    employeeAdjustments);

                // =========================================================
                // Overtime
                // =========================================================

                var employeeOvertimeLinks =
                    await ApplyOvertimeAsync(
                        calculation,
                        employee.Id,
                        period.StartDate,
                        period.EndDate,
                        cancellationToken);


                overtimeLinks.AddRange(
                    employeeOvertimeLinks);


                // =========================================================
                // Unpaid Leave
                // =========================================================

                await ApplyUnpaidLeaveAsync(
                    calculation,
                    employee.Id,
                    period.StartDate,
                    period.EndDate,
                    cancellationToken);


                // =========================================================
                // Validate Payroll Items
                //
                // P2: these are controlled business rejections (400 via
                // the controller classifier), not unexpected errors -
                // Result.Failure instead of an exception, so no 500 and
                // no partial processing.
                // =========================================================

                foreach (var item in calculation.Items)
                {
                    if (string.IsNullOrWhiteSpace(
                            item.ItemName))
                    {
                        return Result.Failure(
                            PayrollGenerationReasons
                                .InvalidPayrollInputFor(
                                    employee.Id));
                    }


                    if (item.Amount < 0)
                    {
                        return Result.Failure(
                            PayrollGenerationReasons
                                .InvalidPayrollInputFor(
                                    employee.Id));
                    }
                }


                // =========================================================
                // Validate Salary
                // =========================================================

                if (calculation.GrossSalary < 0)
                {
                    return Result.Failure(
                        $"Invalid gross salary for employee " +
                        $"{employee.Id}.");
                }


                if (calculation.TotalAllowances < 0)
                {
                    return Result.Failure(
                        $"Invalid total allowances for employee " +
                        $"{employee.Id}.");
                }


                if (calculation.TotalOvertime < 0)
                {
                    return Result.Failure(
                        $"Invalid total overtime for employee " +
                        $"{employee.Id}.");
                }


                if (calculation.TotalDeductions < 0)
                {
                    return Result.Failure(
                        $"Invalid total deductions for employee " +
                        $"{employee.Id}.");
                }


                // =========================================================
                // Net Salary
                // =========================================================

                // Overtime is tracked in TotalOvertime
                // (ApplyOvertimeAsync) and is included once here in
                // NetSalary via "+ calculation.TotalOvertime".
                //
                // Overtime is NOT part of TotalAllowances.
                // TotalAllowances covers salary components,
                // attendance allowances and bonus adjustments only.

                calculation.NetSalary =
                    decimal.Round(
                        calculation.GrossSalary
                        + calculation.TotalOvertime
                        - calculation.TotalDeductions,
                        2,
                        MidpointRounding.AwayFromZero);


                if (calculation.NetSalary < 0)
                {
                    return Result.Failure(
                        $"Net salary cannot be negative for employee " +
                        $"{employee.Id}.");
                }


                // =========================================================
                // Create Payroll
                // =========================================================

                var payroll =
                    CreatePayroll(
                        employee.Id,
                        payrollPeriodId,
                        bankAccount,
                        calculation);


                await _context.Payrolls.AddAsync(
                    payroll,
                    cancellationToken);


                generatedCount++;
            }


            // =============================================================
            // Save Payrolls + PayrollItems
            // =============================================================

            await _context.SaveChangesAsync(
                cancellationToken);


            // =============================================================
            // Link EmployeeOvertime -> PayrollItem
            // =============================================================

            foreach (var link in overtimeLinks)
            {
                if (link.PayrollItem.Id <= 0)
                {
                    throw new Exception(
                        $"PayrollItem ID was not generated " +
                        $"for overtime.");
                }


                link.Overtime.PayrollItemId =
                    link.PayrollItem.Id;
            }
            foreach (var installment in appliedLoanInstallments)
            {
                installment.Status =
                    LoanInstallmentStatus.Applied;
            }

            foreach (var adjustment in appliedAdjustments)
            {
                adjustment.IsApplied = true;
            }

            await _context.SaveChangesAsync(cancellationToken);


            // =============================================================
            // Audit (P2)
            //
            // Written inside the same transaction as the Payroll
            // mutation: it commits together with the rebuilt rows and is
            // rolled back together with them (unchanged P1 design).
            //
            // Action is mode derived: first generation => "Generate
            // Payroll", regeneration => "Regenerate Payroll".
            // =============================================================

            await _auditService.LogAsync(
                PayrollGenerationReasons.SuccessAction(mode),
                "PayrollPeriod",
                payrollPeriodId.ToString(),
                null,
                new
                {
                    PeriodId =
                        payrollPeriodId,

                    Period =
                        $"{period.Month}/{period.Year}",

                    Mode =
                        PayrollGenerationReasons.ModeName(mode),

                    CreatedCount =
                        generatedCount,

                    ReplacedCount =
                        replacedCount,

                    SkippedCount =
                        skippedCount,

                    PriorCalculatedCount =
                        priorCalculatedCount,

                    PriorDraftCount =
                        priorDraftCount,

                    PriorApprovedCount =
                        priorApprovedCount,

                    PriorPaidCount =
                        priorPaidCount
                });


            return Result.Succeeded(
                $"Payroll generation completed successfully. " +
                $"Generated: {generatedCount}, " +
                $"Skipped: {skippedCount}, " +
                $"Replaced: {replacedCount}.");
        }

        public async Task<Result> ApproveAsync(
        int payrollId,
        string userId,
        CancellationToken cancellationToken)
        {
            var payroll =
                await _context.Payrolls
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollId,
                        cancellationToken);

            if (payroll == null)
            {
                return Result.Failure(
                    "Payroll not found.");
            }

            if (payroll.Status != PayrollStatus.Calculated)
            {
                return Result.Failure(
                    "Only calculated payroll can be approved.");
            }

            var oldStatus = payroll.Status;

            payroll.Status = PayrollStatus.Approved;
            payroll.ApprovedByUserId = userId;
            payroll.ApprovedOn = DateTime.UtcNow;

            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                "Approve Payroll",
                "Payroll",
                payroll.Id.ToString(),
                new
                {
                    Status = oldStatus
                },
                new
                {
                    Status = payroll.Status
                });

            return Result.Succeeded(
                "Payroll approved successfully.");
        }

        public async Task<Result> ApprovePeriodAsync(
        int payrollPeriodId,
        string userId,
        CancellationToken cancellationToken)
        {
            var period =
                await _context.PayrollPeriods
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period == null)
            {
                return Result.Failure(
                    "Payroll period was not found.");
            }

            if (period.Status == PayrollPeriodStatus.Closed)
            {
                return Result.Failure(
                    "Payroll period is already closed.");
            }

            var payrolls =
                await _context.Payrolls
                    .Where(x =>
                        x.PayrollPeriodId == payrollPeriodId)
                    .ToListAsync(cancellationToken);

            if (payrolls.Count == 0)
            {
                return Result.Failure(
                    "No payrolls were found for this period.");
            }

            var invalidPayrolls =
                payrolls
                    .Where(x =>
                        x.Status != PayrollStatus.Calculated)
                    .ToList();

            if (invalidPayrolls.Count > 0)
            {
                return Result.Failure(
                    "All payrolls must be in Calculated status before approving the period.");
            }

            var approvedOn = DateTime.UtcNow;

            foreach (var payroll in payrolls)
            {
                payroll.Status =
                    PayrollStatus.Approved;

                payroll.ApprovedByUserId =
                    userId;

                payroll.ApprovedOn =
                    approvedOn;
            }

            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                "Approve Payroll Period",
                "PayrollPeriod",
                payrollPeriodId.ToString(),
                new
                {
                    Status = PayrollStatus.Calculated,
                    PayrollsCount = payrolls.Count
                },
                new
                {
                    Status = PayrollStatus.Approved,
                    PayrollsCount = payrolls.Count,
                    ApprovedBy = userId,
                    ApprovedOn = approvedOn
                });

            return Result.Succeeded(
                $"Payroll period approved successfully. " +
                $"Approved: {payrolls.Count} payroll(s).");
        }

        public async Task<Result> RejectAsync(
        int payrollId,
        CancellationToken cancellationToken)
        {
            var payroll =
                await _context.Payrolls
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollId,
                        cancellationToken);

            if (payroll == null)
            {
                return Result.Failure(
                    "Payroll not found.");
            }

            if (payroll.Status == PayrollStatus.Paid)
            {
                return Result.Failure(
                    "Paid payroll cannot be rejected.");
            }

            if (payroll.Status != PayrollStatus.Calculated)
            {
                return Result.Failure(
                    "Only payroll awaiting approval (calculated) can be rejected.");
            }

            var periodStatus =
                await _context.PayrollPeriods
                    .Where(x =>
                        x.Id == payroll.PayrollPeriodId)
                    .Select(x => x.Status)
                    .FirstOrDefaultAsync(
                        cancellationToken);

            if (periodStatus == PayrollPeriodStatus.Closed)
            {
                return Result.Failure(
                    "Payroll period is closed.");
            }

            var oldStatus = payroll.Status;

            payroll.Status = PayrollStatus.Draft;
            payroll.ApprovedByUserId = null;
            payroll.ApprovedOn = null;

            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                "Reject Payroll",
                "Payroll",
                payroll.Id.ToString(),
                new
                {
                    Status = oldStatus
                },
                new
                {
                    Status = payroll.Status
                });

            return Result.Succeeded(
                "Payroll rejected successfully.");
        }

        public async Task<Result> RejectPeriodAsync(
        int payrollPeriodId,
        CancellationToken cancellationToken)
        {
            var period =
                await _context.PayrollPeriods
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period == null)
            {
                return Result.Failure(
                    "Payroll period was not found.");
            }

            if (period.Status == PayrollPeriodStatus.Closed)
            {
                return Result.Failure(
                    "Payroll period is closed.");
            }

            var payrolls =
                await _context.Payrolls
                    .Where(x =>
                        x.PayrollPeriodId == payrollPeriodId)
                    .ToListAsync(cancellationToken);

            if (payrolls.Count == 0)
            {
                return Result.Failure(
                    "No payrolls were found for this period.");
            }

            var invalidPayrolls =
                payrolls
                    .Where(x =>
                        x.Status != PayrollStatus.Calculated)
                    .ToList();

            if (invalidPayrolls.Count > 0)
            {
                return Result.Failure(
                    "All payrolls must be awaiting approval (calculated) before rejecting the period.");
            }

            foreach (var payroll in payrolls)
            {
                payroll.Status =
                    PayrollStatus.Draft;

                payroll.ApprovedByUserId =
                    null;

                payroll.ApprovedOn =
                    null;
            }

            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                "Reject Payroll Period",
                "PayrollPeriod",
                payrollPeriodId.ToString(),
                new
                {
                    Status = PayrollStatus.Calculated,
                    PayrollsCount = payrolls.Count
                },
                new
                {
                    Status = PayrollStatus.Draft,
                    PayrollsCount = payrolls.Count
                });

            return Result.Succeeded(
                $"Payroll period rejected successfully. " +
                $"Rejected: {payrolls.Count} payroll(s).");
        }

        public async Task<Result> MarkAsPaidAsync(
        int payrollId,
        string userId,
        CancellationToken cancellationToken)
        {
            // =========================================================
            // Validate User
            // =========================================================

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result.Failure(
                    "User ID is required.");
            }


            // =========================================================
            // Get Payroll
            // =========================================================

            var payroll =
                await _context.Payrolls
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollId,
                        cancellationToken);

            if (payroll == null)
            {
                return Result.Failure(
                    "Payroll not found.");
            }


            // =========================================================
            // Validate Payroll Status
            // =========================================================

            if (payroll.Status != PayrollStatus.Approved)
            {
                return Result.Failure(
                    "Only approved payroll can be paid.");
            }


            // =========================================================
            // Transaction
            // =========================================================

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken);

            try
            {
                // =====================================================
                // Get Overtime Records
                // =====================================================

                var overtimes =
                    await _context.EmployeeOvertimes
                        .Where(x =>
                            x.PayrollItem != null &&
                            x.PayrollItem.PayrollId == payroll.Id &&
                            x.PayrollItem.Source ==
                                PayrollItemSource.Overtime &&
                            !x.IsPaid)
                        .ToListAsync(
                            cancellationToken);


                // =====================================================
                // Get Loan Installments
                // =====================================================

                var installments =
                    await _context.EmployeeLoanInstallments
                        .Include(x => x.EmployeeLoan)
                        .Include(x => x.PayrollAdjustment)
                        .Where(x =>
                            x.PayrollAdjustment != null &&
                            x.PayrollAdjustment.EmployeeId ==
                                payroll.EmployeeId &&
                            x.PayrollAdjustment.PayrollPeriodId ==
                                payroll.PayrollPeriodId &&
                            x.Status ==
                                LoanInstallmentStatus.Applied)
                        .ToListAsync(
                            cancellationToken);


                // =====================================================
                // Validate Loan Installments
                // =====================================================

                foreach (var installment in installments)
                {
                    if (installment.EmployeeLoan.Status ==
                        LoanStatus.Cancelled)
                    {
                        return Result.Failure(
                            $"Loan installment #{installment.InstallmentNumber} " +
                            "belongs to a cancelled loan.");
                    }
                }


                // =====================================================
                // Mark Payroll as Paid
                // =====================================================

                var paidOn =
                    DateTime.UtcNow;


                payroll.Status =
                    PayrollStatus.Paid;

                payroll.PaidByUserId =
                    userId;

                payroll.PaidOn =
                    paidOn;


                // =====================================================
                // Mark Overtime as Paid
                // =====================================================

                foreach (var overtime in overtimes)
                {
                    overtime.IsPaid = true;
                }


                // =====================================================
                // Mark Linked Overtime as Paid (P3-B)
                // =====================================================
                //
                // Overtime carried into THIS payroll through an
                // overtime-linked adjustment (SourceOvertimeId) becomes
                // paid only when that adjustment was actually applied in
                // this payroll. Runs inside the same transaction as the
                // Payroll status change.
                //

                var linkedAdjustments =
                    await _context.PayrollAdjustments
                        .Where(x =>
                            x.SourceOvertimeId != null &&
                            x.IsApplied &&
                            x.EmployeeId ==
                                payroll.EmployeeId &&
                            x.PayrollPeriodId ==
                                payroll.PayrollPeriodId)
                        .Include(x => x.SourceOvertime)
                        .ToListAsync(
                            cancellationToken);

                foreach (var adjustment in linkedAdjustments)
                {
                    var linkedOvertime =
                        adjustment.SourceOvertime;

                    if (linkedOvertime != null &&
                        !linkedOvertime.IsPaid)
                    {
                        linkedOvertime.IsPaid = true;
                    }
                }


                // =====================================================
                // Mark Loan Installments as Paid
                // =====================================================

                var paidLoanInstallmentsCount = 0;

                foreach (var installment in installments)
                {
                    // -------------------------------------------------
                    // Prevent duplicate payment
                    // -------------------------------------------------

                    if (installment.Status ==
                        LoanInstallmentStatus.Paid)
                    {
                        continue;
                    }


                    // -------------------------------------------------
                    // Credit basis (SCHEMA :61 / C-01)
                    // -------------------------------------------------
                    //
                    // PaidAmount grows by the money this payroll
                    // actually collected (CollectedAmount), never by
                    // the installment's nominal Amount.
                    //

                    var collected =
                        installment.PayrollAdjustment?.Amount
                        ?? installment.Amount;


                    installment.CollectedAmount =
                        decimal.Round(
                            installment.CollectedAmount +
                            collected,
                            2,
                            MidpointRounding.AwayFromZero);


                    // -------------------------------------------------
                    // Update Loan
                    // -------------------------------------------------

                    var loan =
                        installment.EmployeeLoan;


                    loan.PaidAmount =
                        decimal.Round(
                            loan.PaidAmount +
                            collected,
                            2,
                            MidpointRounding.AwayFromZero);


                    // C-01: RemainingAmount = max(0, T - P - E).
                    // Early-repaid principal is never folded into
                    // PaidAmount (clamp rework, SCHEMA :195/:196).

                    loan.RemainingAmount =
                        Math.Max(
                            0m,
                            decimal.Round(
                                loan.TotalAmount -
                                loan.PaidAmount -
                                loan.EarlyPaidAmount,
                                2,
                                MidpointRounding.AwayFromZero));


                    // -------------------------------------------------
                    // Status (C-09: partial stays Applied)
                    // -------------------------------------------------

                    if (installment.CollectedAmount >=
                        installment.Amount)
                    {
                        installment.Status =
                            LoanInstallmentStatus.Paid;

                        installment.PaidAt =
                            paidOn;

                        paidLoanInstallmentsCount++;
                    }


                    // -------------------------------------------------
                    // Complete Loan (AD-16)
                    // -------------------------------------------------

                    if (loan.RemainingAmount == 0)
                    {
                        loan.Status =
                            LoanStatus.Completed;
                    }
                }
                // =====================================================
                // Save
                // =====================================================

                await _context.SaveChangesAsync(
                    cancellationToken);

                // =====================================================
                // Audit
                // =====================================================

                await _auditService.LogAsync(
                    "Pay Payroll",
                    "Payroll",
                    payroll.Id.ToString(),
                    new
                    {
                        Status =
                            PayrollStatus.Approved
                    },
                    new
                    {
                        Status =
                            PayrollStatus.Paid,

                        PaidOn =
                            paidOn,

                        OvertimeCount =
                            overtimes.Count,

                        LoanInstallmentsCount =
                            paidLoanInstallmentsCount
                    });


         


                // =====================================================
                // Commit
                // =====================================================

                await transaction.CommitAsync(
                    cancellationToken);


                return Result.Succeeded(
                    "Payroll paid successfully.");
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync(
                        cancellationToken);
                }
                catch
                {
                    // Do not hide the original exception.
                }

                throw;
            }
        }

        public async Task<Result> MarkPeriodAsPaidAsync(
        int payrollPeriodId,
        string userId,
        CancellationToken cancellationToken)
        {
            // =========================================================
            // Validate User
            // =========================================================

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result.Failure(
                    "User ID is required.");
            }


            // =========================================================
            // Get Payroll Period
            // =========================================================

            var period =
                await _context.PayrollPeriods
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period == null)
            {
                return Result.Failure(
                    "Payroll period was not found.");
            }


            // =========================================================
            // Get Payrolls
            // =========================================================

            var payrolls =
                await _context.Payrolls
                    .Where(x =>
                        x.PayrollPeriodId ==
                        payrollPeriodId)
                    .ToListAsync(
                        cancellationToken);

            if (payrolls.Count == 0)
            {
                return Result.Failure(
                    "No payrolls were found for this period.");
            }


            // =========================================================
            // Validate Payroll Status
            // =========================================================

            var invalidPayrolls =
                payrolls
                    .Where(x =>
                        x.Status != PayrollStatus.Approved)
                    .ToList();

            if (invalidPayrolls.Count > 0)
            {
                return Result.Failure(
                    "All payrolls must be approved before " +
                    "the payroll period can be paid.");
            }


            // =========================================================
            // Transaction
            // =========================================================

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken);

            try
            {
                var paidOn =
                    DateTime.UtcNow;

                var totalOvertimeCount = 0;
                var totalPaidLoanInstallments = 0;


                // =====================================================
                // Process Payrolls
                // =====================================================

                foreach (var payroll in payrolls)
                {
                    // =================================================
                    // Get Overtime Records
                    // =================================================

                    var overtimes =
                        await _context.EmployeeOvertimes
                            .Where(x =>
                                x.PayrollItem != null &&
                                x.PayrollItem.PayrollId ==
                                    payroll.Id &&
                                x.PayrollItem.Source ==
                                    PayrollItemSource.Overtime &&
                                !x.IsPaid)
                            .ToListAsync(
                                cancellationToken);


                    totalOvertimeCount +=
                        overtimes.Count;


                    // =================================================
                    // Get Loan Installments
                    // =================================================

                    var installments =
                        await _context.EmployeeLoanInstallments
                            .Include(x => x.EmployeeLoan)
                            .Include(x => x.PayrollAdjustment)
                            .Where(x =>
                                x.PayrollAdjustment != null &&
                                x.PayrollAdjustment.EmployeeId ==
                                    payroll.EmployeeId &&
                                x.PayrollAdjustment.PayrollPeriodId ==
                                    payrollPeriodId &&
                                x.Status ==
                                    LoanInstallmentStatus.Applied)
                            .ToListAsync(
                                cancellationToken);


                    // =================================================
                    // Validate Loan Installments
                    // =================================================

                    foreach (var installment in installments)
                    {
                        if (installment.EmployeeLoan.Status ==
                            LoanStatus.Cancelled)
                        {
                            return Result.Failure(
                                $"Loan installment " +
                                $"#{installment.InstallmentNumber} " +
                                $"belongs to a cancelled loan " +
                                $"for employee " +
                                $"{payroll.EmployeeId}.");
                        }
                    }


                    // =================================================
                    // Mark Payroll as Paid
                    // =================================================

                    payroll.Status =
                        PayrollStatus.Paid;

                    payroll.PaidByUserId =
                        userId;

                    payroll.PaidOn =
                        paidOn;


                    // =================================================
                    // Mark Overtime as Paid
                    // =================================================

                    foreach (var overtime in overtimes)
                    {
                        overtime.IsPaid = true;
                    }


                    // =================================================
                    // Mark Linked Overtime as Paid (P3-B)
                    // =================================================
                    //
                    // Overtime carried into THIS payroll through an
                    // overtime-linked adjustment becomes paid only when
                    // that adjustment was actually applied in this
                    // payroll. Same transaction as the payment.
                    //

                    var linkedAdjustments =
                        await _context.PayrollAdjustments
                            .Where(x =>
                                x.SourceOvertimeId != null &&
                                x.IsApplied &&
                                x.EmployeeId ==
                                    payroll.EmployeeId &&
                                x.PayrollPeriodId ==
                                    payrollPeriodId)
                            .Include(x => x.SourceOvertime)
                            .ToListAsync(
                                cancellationToken);

                    foreach (var adjustment in linkedAdjustments)
                    {
                        var linkedOvertime =
                            adjustment.SourceOvertime;

                        if (linkedOvertime != null &&
                            !linkedOvertime.IsPaid)
                        {
                            linkedOvertime.IsPaid = true;
                        }
                    }


                    // =================================================
                    // Mark Loan Installments as Paid
                    // =================================================

                foreach (var installment in installments)
                {
                    // -------------------------------------------------
                    // Prevent duplicate payment
                    // -------------------------------------------------

                    if (installment.Status ==
                        LoanInstallmentStatus.Paid)
                    {
                        continue;
                    }


                    // -------------------------------------------------
                    // Credit basis (SCHEMA :61 / C-01)
                    // -------------------------------------------------
                    //
                    // PaidAmount grows by the money this payroll
                    // actually collected (CollectedAmount), never by
                    // the installment's nominal Amount.
                    //

                    var collected =
                        installment.PayrollAdjustment?.Amount
                        ?? installment.Amount;


                    installment.CollectedAmount =
                        decimal.Round(
                            installment.CollectedAmount +
                            collected,
                            2,
                            MidpointRounding.AwayFromZero);


                    // -------------------------------------------------
                    // Update Loan
                    // -------------------------------------------------

                    var loan =
                        installment.EmployeeLoan;


                    loan.PaidAmount =
                        decimal.Round(
                            loan.PaidAmount +
                            collected,
                            2,
                            MidpointRounding.AwayFromZero);


                    // C-01: RemainingAmount = max(0, T - P - E).
                    // Early-repaid principal is never folded into
                    // PaidAmount (clamp rework, SCHEMA :195/:196).

                    loan.RemainingAmount =
                        Math.Max(
                            0m,
                            decimal.Round(
                                loan.TotalAmount -
                                loan.PaidAmount -
                                loan.EarlyPaidAmount,
                                2,
                                MidpointRounding.AwayFromZero));


                    // -------------------------------------------------
                    // Status (C-09: partial stays Applied)
                    // -------------------------------------------------

                    if (installment.CollectedAmount >=
                        installment.Amount)
                    {
                        installment.Status =
                            LoanInstallmentStatus.Paid;

                        installment.PaidAt =
                            paidOn;

                        totalPaidLoanInstallments++;
                    }


                    // -------------------------------------------------
                    // Complete Loan (AD-16)
                    // -------------------------------------------------

                    if (loan.RemainingAmount == 0)
                    {
                        loan.Status =
                            LoanStatus.Completed;
                    }
                }
                }


          


                // =========================================================
                // Save
                // =========================================================

                await _context.SaveChangesAsync(
                    cancellationToken);


                // =========================================================
                // Commit
                // =========================================================

                await transaction.CommitAsync(
                    cancellationToken);
                // =========================================================
                // Audit
                // =========================================================

                await _auditService.LogAsync(
                    "Pay Payroll Period",
                    "PayrollPeriod",
                    payrollPeriodId.ToString(),
                    new
                    {
                        Status =
                            PayrollStatus.Approved
                    },
                    new
                    {
                        Status =
                            PayrollStatus.Paid,

                        PaidOn =
                            paidOn,

                        PayrollsCount =
                            payrolls.Count,

                        OvertimeCount =
                            totalOvertimeCount,

                        LoanInstallmentsCount =
                            totalPaidLoanInstallments
                    });

                return Result.Succeeded(
                    $"Payroll period paid successfully. " +
                    $"Paid: {payrolls.Count} payroll(s).");
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync(
                        cancellationToken);
                }
                catch
                {
                    // Do not hide the original exception.
                }

                throw;
            }
        }

        public async Task<Result<bool>> ClosePeriodAsync(
            int periodId,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteInTransaction(
                async () =>
                {
                    // --------------------------------------------
                    // Concurrency protocol (Stage 2 hardening): the
                    // period row is locked FIRST - the same
                    // period-row UPDLOCK + HOLDLOCK Draft Recovery
                    // takes as its first in-transaction statement.
                    // Update locks are mutually exclusive, so Close
                    // and recovery serialize on the period status
                    // transition: whichever commits first, the other
                    // then observes the committed status under its
                    // own lock. ExecuteInTransaction releases the
                    // lock on both its Failure rollback and its
                    // Success commit paths.
                    // --------------------------------------------
                    var lockedPeriod =
                        await PayrollStatusLock.ReadPeriodAsync(
                            _context,
                            periodId,
                            forUpdate: true,
                            cancellationToken);

                    if (lockedPeriod is null)
                        return Result<bool>.Failure(
                            "Payroll period not found.");

                    var period =
                        await _context.PayrollPeriods
                            .FirstOrDefaultAsync(
                                x => x.Id == periodId,
                                cancellationToken);

                    if (period is null)
                        return Result<bool>.Failure(
                            "Payroll period not found.");

                    if (period.Status == PayrollPeriodStatus.Closed)
                        return Result<bool>.Failure(
                            "Payroll period already closed.");

                    var payrollCount =
                        await _context.Payrolls
                            .CountAsync(
                                x => x.PayrollPeriodId == periodId,
                                cancellationToken);

                    if (payrollCount == 0)
                        return Result<bool>.Failure(
                            "Cannot close payroll period without payrolls.");

                    var allPaid =
                        await _context.Payrolls
                            .Where(x =>
                                x.PayrollPeriodId == periodId)
                            .AllAsync(
                                x =>
                                    x.Status == PayrollStatus.Paid,
                                cancellationToken);

                    if (!allPaid)
                        return Result<bool>.Failure(
                            "All payrolls must be paid before closing period.");

                    var oldValues = new
                    {
                        Status = period.Status,
                        ClosedOn = period.ClosedOn
                    };

                    period.Status =
                        PayrollPeriodStatus.Closed;

                    period.ClosedOn =
                        DateTime.UtcNow;

                    var newValues = new
                    {
                        Status = period.Status,
                        ClosedOn = period.ClosedOn
                    };

                    await _auditService.LogAsync(
                        "Close",
                        nameof(PayrollPeriod),
                        period.Id.ToString(),
                        oldValues,
                        newValues,
                        cancellationToken: cancellationToken);

                    return Result<bool>.Succeeded(
                        true,
                        "Payroll period closed successfully.");
                },
                cancellationToken);
        }

        public async Task<Result<bool>> ReopenPeriodAsync(
            int periodId,
            CancellationToken cancellationToken = default)
        {
            return await ExecuteInTransaction(
                async () =>
                {
                    var period =
                        await _context.PayrollPeriods
                            .FirstOrDefaultAsync(
                                x => x.Id == periodId,
                                cancellationToken);

                    if (period is null)
                        return Result<bool>.Failure(
                            "Payroll period not found.");

                    if (period.Status != PayrollPeriodStatus.Closed)
                        return Result<bool>.Failure(
                            "Only a closed payroll period can be reopened.");

                    var oldValues = new
                    {
                        Status = period.Status,
                        ClosedOn = period.ClosedOn
                    };

                    period.Status =
                        PayrollPeriodStatus.Open;

                    period.ClosedOn =
                        null;

                    var newValues = new
                    {
                        Status = period.Status,
                        ClosedOn = period.ClosedOn
                    };

                    await _auditService.LogAsync(
                        "Reopen",
                        nameof(PayrollPeriod),
                        period.Id.ToString(),
                        oldValues,
                        newValues,
                        cancellationToken: cancellationToken);

                    return Result<bool>.Succeeded(
                        true,
                        "Payroll period reopened successfully.");
                },
                cancellationToken);
        }

        // =========================================================
        // P2 Stage 2 - Draft Recovery (status only, period wide).
        //
        // The ONLY transition is Draft -> Calculated, applied to the
        // rows of the requested period that are still Draft. The
        // locked Draft selection below makes Calculated / Approved /
        // Paid rows never enter the update set, so they cannot
        // change. Nothing is recalculated, regenerated, created or
        // deleted; no PayrollItem, amount or employee data is
        // touched.
        //
        // Concurrency protocol (Stage 2 hardening): the period status
        // is validated INSIDE the transaction under a period-row
        // UPDLOCK + HOLDLOCK taken by PayrollStatusLock.ReadPeriodAsync
        // - the SAME lock ClosePeriodAsync takes as its first
        // in-transaction statement. Update locks are mutually
        // exclusive, so a concurrent Close and this operation
        // serialize on the period status transition: whichever
        // acquires the lock first commits first, and the other then
        // observes the committed status. A period that became Closed
        // before recovery obtains its protected execution point is
        // rejected there, inside the transaction.
        //
        // Rejected attempts are audited AFTER any opened transaction
        // was rolled back and disposed, so the audit row commits in
        // its own implicit transaction and survives (Phase 1 pattern
        // of GeneratePayrollAsync). Pre-flight rejections (before any
        // transaction exists) audit the same way.
        //
        // The successful recovery and its success audit share ONE
        // transaction: flip the Draft rows, SaveChanges, write the
        // success audit, THEN commit. If the status update or the
        // audit write fails, the transaction is rolled back - the
        // caller gets a controlled failure and no recovered row
        // exists without its audit.
        //
        // A period with no Draft rows is a successful no-op:
        // RecoveredCount = 0 and NO success audit is written.
        // =========================================================
        public async Task<Result<int>> RecoverDraftsAsync(
        int payrollPeriodId,
        CancellationToken cancellationToken)
        {
            var period =
                await _context.PayrollPeriods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period is null)
            {
                var notFound =
                    Result<int>.Failure(
                        "Payroll period was not found.");

                await WriteRecoveryRejectedAuditAsync(
                    payrollPeriodId,
                    periodLabel: null,
                    notFound.Message,
                    cancellationToken);

                return notFound;
            }

            if (period.Status == PayrollPeriodStatus.Closed)
            {
                var closed =
                    Result<int>.Failure(
                        "Payroll period is closed.");

                await WriteRecoveryRejectedAuditAsync(
                    payrollPeriodId,
                    $"{period.Month}/{period.Year}",
                    closed.Message,
                    cancellationToken);

                return closed;
            }

            // Rejection discovered INSIDE the transaction (the
            // period state changed between pre-flight and the
            // protected execution point). The audit is written only
            // after the strategy lambda returned - i.e. after the
            // await using scope disposed the rolled back transaction
            // - so it commits in its OWN transaction and survives.
            string? inTxnRejection = null;

            string? inTxnPeriodLabel = null;

            var strategy =
                _context.Database.CreateExecutionStrategy();

            try
            {
                var recoveryResult = await strategy.ExecuteAsync(
                    async () =>
                    {
                        await using var transaction =
                            await _context.Database
                                .BeginTransactionAsync(
                                    cancellationToken);

                        try
                        {
                            // ---------------------------------------------------------
                            // Protected execution point: the period
                            // row is locked FIRST - exactly as
                            // ClosePeriodAsync locks it - and the
                            // status is validated under that lock.
                            // A concurrent Close cannot commit its
                            // status transition while this
                            // transaction holds the lock, and this
                            // transaction cannot proceed past a
                            // Close that already committed.
                            // ---------------------------------------------------------
                            var lockedPeriod =
                                await PayrollStatusLock
                                    .ReadPeriodAsync(
                                        _context,
                                        payrollPeriodId,
                                        forUpdate: true,
                                        cancellationToken);

                            if (lockedPeriod is null)
                            {
                                inTxnRejection =
                                    "Payroll period was not found.";
                                inTxnPeriodLabel = null;

                                await transaction.RollbackAsync(
                                    cancellationToken);
                                _context.ClearChangeTracker();

                                return Result<int>.Failure(
                                    inTxnRejection);
                            }

                            if ((PayrollPeriodStatus)
                                    lockedPeriod.Status ==
                                PayrollPeriodStatus.Closed)
                            {
                                inTxnRejection =
                                    "Payroll period is closed.";
                                inTxnPeriodLabel =
                                    $"{lockedPeriod.Month}/{lockedPeriod.Year}";

                                await transaction.RollbackAsync(
                                    cancellationToken);
                                _context.ClearChangeTracker();

                                return Result<int>.Failure(
                                    inTxnRejection);
                            }

                            // ---------------------------------------------------------
                            // Authoritative Draft selection under
                            // the period-wide payroll row lock
                            // (same lock Generate takes), so the
                            // set of rows that may be flipped is
                            // frozen until commit.
                            // ---------------------------------------------------------
                            var lockedRows =
                                await PayrollStatusLock.ReadAsync(
                                    _context,
                                    payrollPeriodId,
                                    forUpdate: true,
                                    cancellationToken);

                            var draftIds =
                                lockedRows
                                    .Where(r =>
                                        (PayrollStatus)r.Status ==
                                        PayrollStatus.Draft)
                                    .Select(r => r.Id)
                                    .ToList();

                            // Successful no-op: nothing to change
                            // and no success audit is written.
                            if (draftIds.Count == 0)
                            {
                                await transaction.RollbackAsync(
                                    cancellationToken);
                                _context.ClearChangeTracker();

                                return Result<int>.Succeeded(
                                    0,
                                    "No draft payroll records " +
                                    "were found. Recovered: 0.");
                            }

                            var draftPayrolls =
                                await _context.Payrolls
                                    .Where(x =>
                                        draftIds.Contains(x.Id))
                                    .ToListAsync(
                                        cancellationToken);

                            foreach (var payroll in draftPayrolls)
                            {
                                payroll.Status =
                                    PayrollStatus.Calculated;
                            }

                            await _context.SaveChangesAsync(
                                cancellationToken);

                            await _auditService.LogAsync(
                                RecoverDraftsAuditAction,
                                "PayrollPeriod",
                                payrollPeriodId.ToString(),
                                new
                                {
                                    Status =
                                        PayrollStatus.Draft,
                                    PayrollsCount =
                                        draftPayrolls.Count
                                },
                                new
                                {
                                    Status =
                                        PayrollStatus
                                            .Calculated,
                                    Outcome = "Success",
                                    RecoveredCount =
                                        draftPayrolls.Count,
                                    Period =
                                        $"{period.Month}/{period.Year}"
                                },
                                cancellationToken);

                            await transaction.CommitAsync(
                                cancellationToken);

                            return Result<int>.Succeeded(
                                draftPayrolls.Count,
                                "Payroll drafts recovered " +
                                "successfully. Recovered: " +
                                $"{draftPayrolls.Count}.");
                        }
                        catch
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);
                            _context.ClearChangeTracker();

                            throw;
                        }
                    });

                // ---------------------------------------------------------
                // In-transaction rejection: the strategy lambda
                // already rolled back and returned, and the await
                // using scope above disposed the transaction. The
                // audit now commits in its OWN implicit
                // transaction, so it survives the rollback - same
                // durability guarantee as the pre-flight rejections.
                // ---------------------------------------------------------
                if (inTxnRejection is not null)
                {
                    await WriteRecoveryRejectedAuditAsync(
                        payrollPeriodId,
                        inTxnPeriodLabel,
                        inTxnRejection,
                        cancellationToken);
                }

                return recoveryResult;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // The status flip and the success audit share ONE
                // transaction. Whatever failed inside it, the
                // rollback above restored the pre-operation state,
                // so the caller gets a controlled failure and never
                // a recovered row without its audit.
                return Result<int>.Failure(
                    "Draft recovery failed and was rolled back. " +
                    "No payroll records were changed.");
            }
        }

        // =========================================================
        // Rejected-attempt audit for Draft Recovery.
        //
        // Called EITHER before any mutation transaction is opened
        // (pre-flight rejections) OR after the rolled back
        // transaction was disposed (in-transaction rejections). In
        // both cases LogAsync's SaveChanges commits in its own
        // implicit transaction and the row survives. Payload never
        // implies a mutation: Outcome = "Rejected", Modified = false.
        // Actor is captured by AuditService. Best effort: an audit
        // write failure must never turn a controlled rejection into
        // a 500.
        // =========================================================
        private async Task WriteRecoveryRejectedAuditAsync(
        int payrollPeriodId,
        string? periodLabel,
        string rejectionReason,
        CancellationToken cancellationToken)
        {
            try
            {
                await _auditService.LogAsync(
                    RecoverDraftsAuditAction,
                    "PayrollPeriod",
                    payrollPeriodId.ToString(),
                    null,
                    new
                    {
                        Outcome = "Rejected",
                        Reason = rejectionReason,
                        Period = periodLabel,
                        Modified = false
                    },
                    cancellationToken);
            }
            catch
            {
                // The deterministic rejection reason must still
                // reach the caller.
            }
        }
        //============= Helpers =================


        private async Task<List<EmployeeSalaryComponent>>
         GetEmployeeComponentsAsync(
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
        {
            return await _context.EmployeeSalaryComponents
                .Include(x => x.SalaryComponent)
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.IsActiveComponent &&
                    x.EffectiveFrom <= endDate &&
                    (
                        x.EffectiveTo == null ||
                        x.EffectiveTo >= startDate
                    ))
                .ToListAsync(cancellationToken);
        }

        // =========================================================
        // Regeneration Preconditions
        //
        // Strictly read-only. Returns null when every employee to be
        // processed has usable payroll input, otherwise the single
        // failure that must reject the whole operation without changing
        // any row.
        //
        // Employees without any effective salary component are NOT an
        // error here (P2 rule D): the generation loop skips them and
        // counts them only in SkippedCount.
        // =========================================================
        private async Task<Result?> ValidateGenerationAsync(
        PayrollPeriod period,
        IReadOnlyList<EmployeeEntity> employees,
        CancellationToken cancellationToken)
        {
            // ---------------------------------------------------------
            // Every active employee without an effective salary
            // component is skipped later - no further input is required
            // from them. Everyone else needs a usable primary bank
            // account (invalid / incomplete input => whole operation
            // rejected, HTTP 400).
            // ---------------------------------------------------------

            foreach (var employee in employees)
            {
                var employeeComponents =
                    await GetEmployeeComponentsAsync(
                        employee.Id,
                        period.StartDate,
                        period.EndDate,
                        cancellationToken);

                if (employeeComponents.Count == 0)
                {
                    continue;
                }

                var bankAccount =
                    await GetPrimaryBankAccountAsync(
                        employee.Id,
                        cancellationToken);

                var bankFailure =
                    ValidateBankAccount(
                        employee.Id,
                        bankAccount);

                if (bankFailure is not null)
                {
                    return bankFailure;
                }
            }

            return null;
        }

        // =========================================================
        // Period wide status gate (P1 all-or-nothing rule, unchanged
        // semantics): every existing Payroll row of the period must be
        // Calculated. A single Draft / Approved / Paid row rejects the
        // ENTIRE operation (P2: HTTP 409) before any mutation, with no
        // partial processing of eligible rows.
        // =========================================================
        private static Result? ValidateExistingPayrollStatuses(
        IReadOnlyList<PayrollStatusLock.PayrollStatusRow> existingPayrolls)
        {
            var blockedPayrolls = existingPayrolls
                .Where(x =>
                    (PayrollStatus)x.Status !=
                    PayrollStatus.Calculated)
                .ToList();

            if (blockedPayrolls.Count > 0)
            {
                return Result.Failure(
                    PayrollGenerationReasons.BlockingStatuses);
            }

            return null;
        }

        // =========================================================
        // Rejected attempt audit (P2 rule F).
        //
        // Persistence path is INDEPENDENT of the Payroll mutation
        // transaction that may be rolled back:
        //   * phase 1 rejections run before BeginTransaction, so
        //     LogAsync's SaveChanges opens its own implicit
        //     transaction;
        //   * phase 2 rejections are written only after the strategy
        //     lambda returned, i.e. after the await using scope
        //     disposed the rolled back transaction, so again the
        //     audit commits in a fresh transaction.
        //
        // Payload never implies a mutation: Outcome = "Rejected",
        // Modified = false. Actor (UserId / UserName / IP / user
        // agent) is captured by AuditService itself.
        //
        // Best effort: an audit write failure must never turn a
        // controlled rejection into an unexpected 500.
        // =========================================================
        private async Task WriteRejectedAuditAsync(
        int payrollPeriodId,
        PayrollPeriod? period,
        PayrollGenerationMode mode,
        Result failure,
        CancellationToken cancellationToken)
        {
            var action =
                PayrollGenerationReasons.RejectedAction(mode);

            try
            {
                await _auditService.LogAsync(
                    action,
                    "PayrollPeriod",
                    payrollPeriodId.ToString(),
                    null,
                    new
                    {
                        Mode =
                            PayrollGenerationReasons.ModeName(mode),

                        Outcome =
                            "Rejected",

                        Reason =
                            failure.Message,

                        Period =
                            period is null
                                ? null
                                : $"{period.Month}/{period.Year}",

                        Modified =
                            false
                    },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                // Best effort: a rejected-audit write failure must
                // never turn a controlled rejection into HTTP 500.
                // Structured logging preserves observability of the
                // lost audit without replacing the original Result.
                _logger?.LogError(
                    ex,
                    "Failed to persist rejected audit for payroll " +
                    "period {PayrollPeriodId}, mode {Mode}, action " +
                    "{Action}, reason {Reason}",
                    payrollPeriodId,
                    PayrollGenerationReasons.ModeName(mode),
                    action,
                    failure.Message);
            }
        }

        // =========================================================
        // Technical failure audit (P2 L2).
        //
        // Written ONLY from the outer catch around the full
        // Generate/Regenerate flow (preflight + transactional core),
        // after any open transaction has been rolled back and
        // ChangeTracker state cleared by the inner catch. Distinct
        // from controlled rejections: action uses FailedAction and
        // Outcome = "Failed".
        //
        // Persistence uses an independent bounded token - never the
        // request token - so a cancelled client request cannot block
        // or skip the write via an already-cancelled token, and a
        // hung database cannot stall teardown unbounded.
        //
        // Best effort: audit failure is logged and swallowed; the
        // original exception is always rethrown by the caller.
        // =========================================================
        private async Task WriteTechnicalFailureAuditAsync(
        int payrollPeriodId,
        PayrollPeriod? period,
        PayrollGenerationMode mode,
        Exception exception)
        {
            var action =
                PayrollGenerationReasons.FailedAction(mode);

            try
            {
                using var auditCancellation =
                    new CancellationTokenSource(
                        FailureAuditTimeout);

                await _auditService.LogAsync(
                    action,
                    "PayrollPeriod",
                    payrollPeriodId.ToString(),
                    null,
                    new
                    {
                        Mode =
                            PayrollGenerationReasons.ModeName(mode),

                        Outcome =
                            "Failed",

                        ExceptionType =
                            exception.GetType().FullName,

                        ExceptionMessage =
                            exception.Message,

                        Period =
                            period is null
                                ? null
                                : $"{period.Month}/{period.Year}",

                        Modified =
                            false
                    },
                    auditCancellation.Token);
            }
            catch (Exception auditException)
            {
                _logger?.LogError(
                    auditException,
                    "Failed to persist technical-failure audit for " +
                    "payroll period {PayrollPeriodId}, mode {Mode}, " +
                    "action {Action}, original exception " +
                    "{OriginalExceptionType}",
                    payrollPeriodId,
                    PayrollGenerationReasons.ModeName(mode),
                    action,
                    exception.GetType().FullName);
            }
        }

        private async Task<EmployeeBankAccountEntity?>
            GetPrimaryBankAccountAsync(
        int employeeId,
        CancellationToken cancellationToken)
        {
            return await _context.EmployeeBankAccounts
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.EmployeeId == employeeId &&
                        x.IsPrimary &&
                        x.IsActive,
                    cancellationToken);
        }

        private static Result? ValidateBankAccount(
        int employeeId,
        EmployeeBankAccountEntity? bankAccount)
        {
            if (bankAccount == null)
            {
                return Result.Failure(
                    $"Employee '{employeeId}' does not have " +
                    "an active primary bank account.");
            }


            if (string.IsNullOrWhiteSpace(bankAccount.BankName))
            {
                return Result.Failure(
                    $"Employee '{employeeId}' primary bank account " +
                    "does not have a bank name.");
            }


            if (string.IsNullOrWhiteSpace(
                    bankAccount.AccountNumber) &&
                string.IsNullOrWhiteSpace(
                    bankAccount.IBAN))
            {
                return Result.Failure(
                    $"Employee '{employeeId}' primary bank account " +
                    "must contain an account number or IBAN.");
            }

            return null;
        }

        private async Task<Result<bool>> ExecuteInTransaction(
    Func<Task<Result<bool>>> action,
    CancellationToken cancellationToken)
        {
            var strategy =
                _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(
                async () =>
                {
                    await using var transaction =
                        await _context.Database
                            .BeginTransactionAsync(
                                cancellationToken);

                    try
                    {
                        var result = await action();

                        if (!result.Success)
                        {
                            await transaction.RollbackAsync(
                                cancellationToken);

                            return result;
                        }

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        await transaction.CommitAsync(
                            cancellationToken);

                        return result;
                    }
                    catch
                    {
                        await transaction.RollbackAsync(
                            cancellationToken);

                        throw;
                    }
                });
        }

        private async Task ApplyAttendanceAsync(
       PayrollCalculationResult calculation,
       int employeeId,
       PayrollPeriod period,
       IReadOnlyDictionary<int, SalaryComponent> salaryComponents,
       CancellationToken cancellationToken)
        {
            var basicSalary= 
                await _calculationService.GetBasicSalaryAsync(employeeId,cancellationToken); 


            var attendanceItems =
                await _attendancePayrollCalculator
                    .CalculateAsync(
                        employeeId,
                        period.StartDate,
                        period.EndDate,
                        basicSalary,
                        cancellationToken);

            foreach (var item in attendanceItems)
            {
                calculation.Items.Add(item);

                if (!item.SalaryComponentId.HasValue)
                    continue;

                if (!salaryComponents.TryGetValue(
                        item.SalaryComponentId.Value,
                        out var component))
                    continue;

                if (component.Type == SalaryComponentType.Allowance)
                {
                    calculation.TotalAllowances += item.Amount;
                }
                else
                {
                    calculation.TotalDeductions += item.Amount;
                }
            }
        }

        private async Task<List<PayrollAdjustment>> ApplyAdjustmentsAsync(
         PayrollCalculationResult calculation,
         int employeeId,
         int payrollPeriodId,
         List<EmployeeLoanInstallment> loanInstallments,
         CancellationToken cancellationToken)
        {
            var adjustments =
                await _context.PayrollAdjustments
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.PayrollPeriodId == payrollPeriodId &&
                    !x.IsApplied &&
                    // C-06 / F-004 sweep hardening (choke point):
                    // never collect an adjustment whose installment
                    // is no longer Pending (Cancelled / PaidEarly /
                    // Skipped / Applied / Paid). History rows are
                    // preserved - only the deduction is excluded.
                    !_context.EmployeeLoanInstallments.Any(i =>
                        i.PayrollAdjustmentId == x.Id &&
                        i.Status !=
                            LoanInstallmentStatus.Pending))
                .ToListAsync(cancellationToken);


            // =========================================================
            // Loan Adjustments
            // =========================================================

            foreach (var installment in loanInstallments)
            {
                var adjustment =
                    installment.PayrollAdjustment;

                if (adjustment == null)
                    continue;

                if (!adjustments.Contains(adjustment))
                {
                    adjustments.Add(adjustment);
                }
            }


            if (adjustments.Count == 0)
                return [];


            // =========================================================
            // Create Payroll Items
            // =========================================================

            foreach (var adjustment in adjustments)
            {
                calculation.Items.Add(
                    new PayrollItem
                    {
                        SalaryComponentId =
                            adjustment.SalaryComponentId,

                        Amount =
                            adjustment.Amount,

                        ItemName =
                            adjustment.Title,

                        Description =
                            adjustment.Notes,

                        Source =
                            PayrollItemSource.Adjustment,

                        Type =
                            adjustment.Type == AdjustmentType.Bonus
                                ? SalaryComponentType.Allowance
                                : SalaryComponentType.Deduction
                    });


                switch (adjustment.Type)
                {
                    case AdjustmentType.Bonus:

                        calculation.TotalAllowances +=
                            adjustment.Amount;

                        break;

                    case AdjustmentType.Deduction:

                        calculation.TotalDeductions +=
                            adjustment.Amount;

                        break;
                }
            }


            return adjustments;
        }


        private async Task<List<EmployeeLoanInstallment>>
       ApplyLoanInstallmentsAsync(
           int employeeId,
           int payrollPeriodId,
           CancellationToken cancellationToken)
        {
            // =========================================================
            // Get Payroll Period
            // =========================================================

            var period =
                await _context.PayrollPeriods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period == null)
                return [];


            // =========================================================
            // Get Pending Installments
            // =========================================================
            //
            // Only:
            // - Same employee
            // - Active loan
            // - Current payroll period
            // - Pending installment
            //
            // =========================================================

            var installments =
                await _context.EmployeeLoanInstallments
                    .Include(x => x.EmployeeLoan)
                    .Include(x => x.PayrollAdjustment)
                    .Where(x =>
                        x.EmployeeLoan.EmployeeId == employeeId &&

                        x.EmployeeLoan.Status ==
                            LoanStatus.Active &&

                        x.DueDate >= period.StartDate &&
                        x.DueDate <= period.EndDate &&

                        x.Status ==
                            LoanInstallmentStatus.Pending)
                    .OrderBy(x => x.DueDate)
                    .ThenBy(x => x.InstallmentNumber)
                    .ToListAsync(
                        cancellationToken);


            if (installments.Count == 0)
                return [];


            // =========================================================
            // Create / Restore Payroll Adjustments
            // =========================================================

            foreach (var installment in installments)
            {
                PayrollAdjustment? adjustment =
                    installment.PayrollAdjustment;


                // =====================================================
                // Existing Adjustment
                // =====================================================

                if (adjustment != null)
                {
                    // It must belong to the current payroll period.
                    if (adjustment.PayrollPeriodId !=
                        payrollPeriodId)
                    {
                        continue;
                    }


                    // The adjustment is going to be included
                    // in the current payroll again.

                    adjustment.IsApplied = false;
                }


                // =====================================================
                // Create Adjustment
                // =====================================================

                else
                {
                    adjustment =
                        new PayrollAdjustment
                        {
                            EmployeeId =
                                employeeId,

                            PayrollPeriodId =
                                payrollPeriodId,

                            SalaryComponentId =
                                null,

                            Type =
                                AdjustmentType.Deduction,

                            Title =
                                $"{installment.EmployeeLoan.Title} - " +
                                $"Installment #{installment.InstallmentNumber}",

                            Notes =
                                $"Loan installment #{installment.InstallmentNumber}",

                            Amount =
                                installment.Amount,

                            IsApplied =
                                false
                        };


                    await _context.PayrollAdjustments.AddAsync(
                        adjustment,
                        cancellationToken);


                    installment.PayrollAdjustment =
                        adjustment;
                }


                // =====================================================
                // IMPORTANT
                // =====================================================
                //
                // DO NOT change:
                //
                // installment.Status = Applied;
                //
                // It remains Pending until payroll is successfully
                // generated and saved.
                //
            }


            // =========================================================
            // IMPORTANT
            // =========================================================
            //
            // No SaveChangesAsync here.
            //
            // The caller GeneratePayrollAsync will save:
            //
            // Payroll
            // PayrollItems
            // PayrollAdjustments
            // Loan Installments
            //
            // together.
            //
            // =========================================================

            return installments;
        }


        private async Task<List<OvertimePayrollItemLink>>
           ApplyOvertimeAsync(
           PayrollCalculationResult calculation,
           int employeeId,
           DateOnly startDate,
           DateOnly endDate,
           CancellationToken cancellationToken)
        {
            var overtimeComponentId =
                await _context.SalaryComponents
                    .Where(x =>
                        x.Code ==
                        SalaryComponentCodes.Overtime)
                    .Select(x => x.Id)
                    .FirstOrDefaultAsync(
                        cancellationToken);

            if (overtimeComponentId == 0)
            {
                throw new Exception(
                    "OVERTIME salary component not found.");
            }

            var startDateTime = startDate.ToDateTime(TimeOnly.MinValue);
            var endDateTime = endDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

            var overtimes =
                await _context.EmployeeOvertimes
                    .Where(x =>
                        x.EmployeeId == employeeId &&
                        x.StartDateTime >= startDateTime &&
                        x.StartDateTime < endDateTime &&
                        x.Status == OvertimeStatus.Approved &&
                        !x.IsPaid &&
                        x.PayrollItemId == null &&
                        x.Amount > 0)
                    .OrderBy(x => x.StartDateTime)
                    .ToListAsync(
                        cancellationToken);


            if (overtimes.Count == 0)
                return [];


            var links =
                new List<OvertimePayrollItemLink>();


            foreach (var overtime in overtimes)
            {
                var amount =
                    decimal.Round(
                        overtime.Amount,
                        2,
                        MidpointRounding.AwayFromZero);


                var payrollItem =
                    new PayrollItem
                    {
                        SalaryComponentId =
                            overtimeComponentId,

                        Amount =
                            amount,

                        ItemName =
                            "Overtime",

                        Description =
                            $"Overtime - {overtime.StartDateTime:yyyy-MM-dd}",

                        Source =
                            PayrollItemSource.Overtime,

                        Type =
                            SalaryComponentType.Allowance
                    };


                calculation.Items.Add(
                    payrollItem);


                links.Add(
                    new OvertimePayrollItemLink
                    {
                        Overtime =
                            overtime,

                        PayrollItem =
                            payrollItem
                    });


                calculation.TotalOvertime +=
                    amount;

            }


            return links;
        }

        private static Payroll CreatePayroll(
        int employeeId,
        int payrollPeriodId,
        EmployeeBankAccountEntity bankAccount,
        PayrollCalculationResult calculation)
        {
            if (bankAccount == null)
            {
                throw new Exception(
                    $"Primary bank account is required " +
                    $"for employee {employeeId}.");
            }


            if (string.IsNullOrWhiteSpace(
                    bankAccount.BankName))
            {
                throw new Exception(
                    $"Bank name is required " +
                    $"for employee {employeeId}.");
            }


            if (string.IsNullOrWhiteSpace(
                    bankAccount.AccountNumber) &&
                string.IsNullOrWhiteSpace(
                    bankAccount.IBAN))
            {
                throw new Exception(
                    $"Account number or IBAN is required " +
                    $"for employee {employeeId}.");
            }


            foreach (var item in calculation.Items)
            {
                if (string.IsNullOrWhiteSpace(
                        item.ItemName))
                {
                    throw new Exception(
                        $"PayrollItem has no ItemName. " +
                        $"EmployeeId={employeeId}, " +
                        $"SalaryComponentId={item.SalaryComponentId}, " +
                        $"Amount={item.Amount}");
                }
            }


            return new Payroll
            {
                EmployeeId =
                    employeeId,

                PayrollPeriodId =
                    payrollPeriodId,

                GrossSalary =
                    calculation.GrossSalary,

                TotalAllowances =
                    calculation.TotalAllowances,

                TotalOvertime =
                    calculation.TotalOvertime,

                TotalDeductions =
                    calculation.TotalDeductions,

                NetSalary =
                    calculation.NetSalary,

                Status =
                    PayrollStatus.Calculated,

                BankName =
                    bankAccount.BankName,

                BankAccountNumber =
                    bankAccount.AccountNumber,

                IBAN =
                    bankAccount.IBAN,

                PayrollItems =
                    calculation.Items
            };
        }

        private async Task ApplyUnpaidLeaveAsync(
        PayrollCalculationResult calculation,
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
        {
            var items =
                await _unpaidLeavePayrollCalculator.CalculateAsync(
                    employeeId,
                    startDate,
                    endDate,
                    calculation.GrossSalary,
                    cancellationToken);


            if (!items.Any())
                return;


            foreach (var item in items)
            {
                calculation.Items.Add(item);

                calculation.TotalDeductions +=
                    item.Amount;
            }
        }

        private async Task ResetPayrollAsync(
        Payroll payroll,
        PayrollPeriod period,
        CancellationToken cancellationToken)
        {
            // =========================================================
            // Paid Payroll Cannot Be Regenerated
            // =========================================================

            if (payroll.Status == PayrollStatus.Paid)
            {
                throw new Exception(
                    "Cannot regenerate a paid payroll.");
            }


            // =========================================================
            // Reset Overtime Payroll Links
            // =========================================================

            var startDateTime =
           period.StartDate.ToDateTime(TimeOnly.MinValue);

            var endDateTimeExclusive =
                period.EndDate
                    .AddDays(1)
                    .ToDateTime(TimeOnly.MinValue);

            var overtimes =
                await _context.EmployeeOvertimes
                   .Where(x =>
                    x.EmployeeId == payroll.EmployeeId &&
                    x.StartDateTime >= startDateTime &&
                    x.StartDateTime < endDateTimeExclusive &&
                    x.PayrollItemId != null)
                   .ToListAsync(
                        cancellationToken);


            foreach (var overtime in overtimes)
            {
                // لا نغيّر:
                // Amount
                // HourlyRate
                // Multiplier
                // IsPaid

                overtime.PayrollItemId = null;
            }


            // =========================================================
            // Reset Payroll Adjustments
            // =========================================================

            var adjustments =
           await _context.PayrollAdjustments
          .Where(x =>
              x.EmployeeId == payroll.EmployeeId &&
              x.PayrollPeriodId == payroll.PayrollPeriodId &&
              x.IsApplied)
          .ToListAsync(cancellationToken);

            foreach (var adjustment in adjustments)
            {
                adjustment.IsApplied = false;
            }

            // =========================================================
            // Reset Loan Installments
            // =========================================================

            var loanInstallments =
                await _context.EmployeeLoanInstallments
                    .Where(x =>
                        x.PayrollAdjustment != null &&
                        x.PayrollAdjustment.PayrollPeriodId ==
                            payroll.PayrollPeriodId &&
                        x.EmployeeLoan.EmployeeId ==
                            payroll.EmployeeId &&
                        x.Status ==
                            LoanInstallmentStatus.Applied)
                    .ToListAsync(
                        cancellationToken);


            foreach (var installment in loanInstallments)
            {
                installment.Status =
                    LoanInstallmentStatus.Pending;

                installment.PayrollAdjustment!.IsApplied = false;

            }
            // =========================================================
            // Delete Payroll Items
            // =========================================================

            if (payroll.PayrollItems != null &&
                payroll.PayrollItems.Count > 0)
            {
                _context.PayrollItems.RemoveRange(
                    payroll.PayrollItems);
            }


            // =========================================================
            // Delete Payroll
            // =========================================================

            _context.Payrolls.Remove(
                payroll);
            await _context.SaveChangesAsync(cancellationToken);
        }

        private sealed class OvertimePayrollItemLink
        {
            public EmployeeOvertime Overtime { get; init; } = null!;

            public PayrollItem PayrollItem { get; init; } = null!;
        }

    private async Task<List<EmployeeLoanInstallment>>
    SkipSuspendedLoanInstallmentsAsync(
        int employeeId,
        int payrollPeriodId,
        CancellationToken cancellationToken)
        {
            // =========================================================
            // Get Payroll Period
            // =========================================================

            var period =
                await _context.PayrollPeriods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == payrollPeriodId,
                        cancellationToken);

            if (period == null)
                return [];


            // =========================================================
            // Get Pending Installments
            // =========================================================
            //
            // Only:
            // - Same employee
            // - Suspended loan
            // - Current payroll period
            // - Pending installments
            //
            // =========================================================

            var installments =
                await _context.EmployeeLoanInstallments
                    .Include(x => x.EmployeeLoan)
                    .Where(x =>
                        x.EmployeeLoan.EmployeeId == employeeId &&

                        x.EmployeeLoan.Status ==
                            LoanStatus.Suspended &&

                        x.DueDate >= period.StartDate &&
                        x.DueDate <= period.EndDate &&

                        x.Status ==
                            LoanInstallmentStatus.Pending)
                    .OrderBy(x => x.DueDate)
                    .ThenBy(x => x.InstallmentNumber)
                    .ToListAsync(
                        cancellationToken);


            if (installments.Count == 0)
                return [];


            // =========================================================
            // Skip Installments
            // =========================================================

            var skippedAt =
                DateOnly.FromDateTime(
                    DateTime.UtcNow);


            foreach (var installment in installments)
            {
                installment.Status =
                    LoanInstallmentStatus.Skipped;

                installment.SkippedAt =
                    skippedAt;

                installment.SkipReason =
                    "Loan suspended";
            }


            // =========================================================
            // IMPORTANT
            // =========================================================
            //
            // Do not call SaveChangesAsync here.
            //
            // GeneratePayrollAsync should control the transaction
            // and save everything together.
            //
            // =========================================================

            return installments;
        }
    }

  }
