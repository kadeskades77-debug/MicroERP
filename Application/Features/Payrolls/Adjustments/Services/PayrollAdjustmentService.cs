using AutoMapper;
using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Application.Features.Payrolls.Adjustments.Interfaces;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Payrolls.Adjustments.Services;

public class PayrollAdjustmentService
    : IPayrollAdjustmentService
{
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;
    private readonly IMapper _mapper;
    private readonly IValidator<CreatePayrollAdjustmentForAllEmployeesDto>
        _batchValidator;


    public PayrollAdjustmentService(
        IApplicationDbContext context,
        IMapper mapper,
        IAuditService auditService,
        IValidator<CreatePayrollAdjustmentForAllEmployeesDto> batchValidator)
    {
        _context = context;
        _mapper = mapper;
        _auditService = auditService;
        _batchValidator = batchValidator;
    }



    public async Task<Result<PayrollAdjustmentDto>> CreateAsync(
        CreatePayrollAdjustmentDto dto,
        CancellationToken cancellationToken)
    {
        // =========================================================
        // Overtime-linked adjustment (P3-B)
        // =========================================================

        if (dto.SourceOvertimeId.HasValue)
        {
            return await CreateFromOvertimeAsync(
                dto,
                cancellationToken);
        }


        // =========================================================
        // Employee
        // =========================================================

        var employeeEligible =
            await _context.Employees
                .AnyAsync(
                    x =>
                        x.Id == dto.EmployeeId &&
                        x.IsActive,
                    cancellationToken);

        if (!employeeEligible)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Employee not found or is not eligible.");
        }


        // =========================================================
        // Validation
        // =========================================================

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Adjustment title is required.");
        }


        if (dto.Amount <= 0)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Adjustment amount must be greater than zero.");
        }


        // =========================================================
        // Payroll Period
        // =========================================================

        var period =
            await _context.PayrollPeriods
                .FirstOrDefaultAsync(
                    x => x.Id == dto.PayrollPeriodId,
                    cancellationToken);

        if (period == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Payroll period not found.");
        }


        if (period.Status == PayrollPeriodStatus.Closed)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Cannot create an adjustment for a closed payroll period.");
        }


        // =========================================================
        // Salary Component
        // =========================================================

        if (dto.SalaryComponentId.HasValue)
        {
            var salaryComponentExists =
                await _context.SalaryComponents
                    .AnyAsync(
                        x => x.Id == dto.SalaryComponentId.Value,
                        cancellationToken);

            if (!salaryComponentExists)
            {
                return Result<PayrollAdjustmentDto>
                    .Failure(
                        "Salary component not found.");
            }
        }


        // =========================================================
        // Create
        // =========================================================

        var entity =
            _mapper.Map<PayrollAdjustment>(dto);

        entity.IsApplied = false;


        // =========================================================
        // Atomic unit: adjustment row + audit row share ONE
        // transaction on the scoped ApplicationDbContext.
        // AuditService is resolved with the very same scoped
        // context/connection, so its SaveChanges runs inside this
        // transaction and is rolled back with it.
        // =========================================================

        await using var transaction =
            await _context.Database
                .BeginTransactionAsync(
                    cancellationToken);

        try
        {
            await _context.PayrollAdjustments
                .AddAsync(
                    entity,
                    cancellationToken);


            await _context.SaveChangesAsync(
                cancellationToken);


            // =========================================================
            // Audit (P3-B: every successful create is audited)
            // =========================================================
            //
            // Saved BEFORE the commit but inside the same transaction:
            // a failed adjustment save never lets an audit record
            // escape, and a failed audit undoes the adjustment
            // (same ordering convention as Update/Delete below).
            //

            await _auditService.LogAsync(
                "Create",
                "PayrollAdjustment",
                entity.Id.ToString(),
                null,
                new
                {
                    entity.EmployeeId,
                    entity.PayrollPeriodId,
                    entity.SalaryComponentId,
                    entity.Type,
                    entity.Title,
                    entity.Notes,
                    entity.Amount,
                    entity.IsApplied
                },
                cancellationToken);


            await transaction.CommitAsync(
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }


        // =========================================================
        // Reload
        // =========================================================

        var result =
            await _context.PayrollAdjustments
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.PayrollPeriod)
                .Include(x => x.SalaryComponent)
                .FirstAsync(
                    x => x.Id == entity.Id,
                    cancellationToken);


        return Result<PayrollAdjustmentDto>
            .Succeeded(
                _mapper.Map<PayrollAdjustmentDto>(result));
    }

    // =========================================================
    // P3-B: create a linked adjustment that carries an approved
    // EmployeeOvertime into a LATER payroll period.
    // =========================================================
    //
    // The original Paid payroll is never touched. All client-supplied
    // values that the server can derive from the overtime record are
    // cross-checked and rejected on mismatch; Amount comes from the
    // stored EmployeeOvertime.Amount only.
    //
    private async Task<Result<PayrollAdjustmentDto>> CreateFromOvertimeAsync(
        CreatePayrollAdjustmentDto dto,
        CancellationToken cancellationToken)
    {
        var overtimeId =
            dto.SourceOvertimeId!.Value;


        // =========================================================
        // (1) Overtime exists
        // =========================================================

        var overtime =
            await _context.EmployeeOvertimes
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == overtimeId,
                    cancellationToken);

        if (overtime == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Overtime record not found.");
        }


        // =========================================================
        // (6) Duplicate pre-check (friendly layer)
        // =========================================================
        //
        // The filtered unique index on SourceOvertimeId remains the
        // concurrency-safe guarantee; this check only produces a
        // deterministic message for the common case.
        //

        var duplicateExists =
            await _context.PayrollAdjustments
                .AsNoTracking()
                .AnyAsync(
                    x => x.SourceOvertimeId == overtimeId,
                    cancellationToken);

        if (duplicateExists)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "An adjustment already exists for this overtime record.");
        }


        // =========================================================
        // (2) Status is Approved
        // =========================================================

        if (overtime.Status != OvertimeStatus.Approved)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Only approved overtime can be linked to an adjustment.");
        }


        // =========================================================
        // (3) Amount > 0
        // =========================================================

        if (overtime.Amount <= 0)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Overtime amount must be greater than zero.");
        }


        // =========================================================
        // (4) Not already paid
        // =========================================================

        if (overtime.IsPaid)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Overtime has already been paid.");
        }


        // =========================================================
        // (5) Not already applied to a payroll item
        // =========================================================

        if (overtime.PayrollItemId != null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Overtime is already included in a payroll.");
        }


        // =========================================================
        // Derived fields: EmployeeId
        // =========================================================

        if (dto.EmployeeId != overtime.EmployeeId)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Employee does not match the overtime record.");
        }


        // =========================================================
        // Employee eligibility
        // =========================================================

        var employeeEligible =
            await _context.Employees
                .AnyAsync(
                    x =>
                        x.Id == overtime.EmployeeId &&
                        x.IsActive,
                    cancellationToken);

        if (!employeeEligible)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Employee not found or is not eligible.");
        }


        // =========================================================
        // Derived fields: Type must be Bonus
        // =========================================================

        if (dto.Type != AdjustmentType.Bonus)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "An overtime-linked adjustment must be of type Bonus.");
        }


        // =========================================================
        // Derived fields: Amount comes from the stored overtime
        // =========================================================

        if (dto.Amount != overtime.Amount)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    $"Amount must match the approved overtime amount " +
                    $"of {overtime.Amount:0.##}.");
        }


        // =========================================================
        // Derived fields: SalaryComponent is the OVERTIME component
        // =========================================================

        var overtimeComponent =
            await _context.SalaryComponents
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.Code ==
                        SalaryComponentCodes.Overtime,
                    cancellationToken);

        if (overtimeComponent == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "OVERTIME salary component not found.");
        }

        if (dto.SalaryComponentId.HasValue &&
            dto.SalaryComponentId.Value !=
                overtimeComponent.Id)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Salary component must be the OVERTIME component " +
                    "for an overtime-linked adjustment.");
        }


        // =========================================================
        // Derived fields: Title follows the overtime item
        // convention ("Overtime - yyyy-MM-dd")
        // =========================================================

        var derivedTitle =
            $"Overtime - {overtime.StartDateTime:yyyy-MM-dd}";

        var title =
            string.IsNullOrWhiteSpace(dto.Title)
                ? derivedTitle
                : dto.Title;

        if (title != derivedTitle)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    $"Title for an overtime-linked adjustment must be " +
                    $"'{derivedTitle}'.");
        }


        // =========================================================
        // (9) Target payroll period exists and is not Closed
        // =========================================================

        var targetPeriod =
            await _context.PayrollPeriods
                .FirstOrDefaultAsync(
                    x => x.Id == dto.PayrollPeriodId,
                    cancellationToken);

        if (targetPeriod == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Payroll period not found.");
        }

        if (targetPeriod.Status == PayrollPeriodStatus.Closed)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Cannot create an adjustment for a closed payroll period.");
        }


        // =========================================================
        // (7) Original payroll period identifiable from the
        // overtime date
        // =========================================================

        var overtimeDate =
            DateOnly.FromDateTime(overtime.StartDateTime);

        var originalPeriod =
            await _context.PayrollPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.StartDate <= overtimeDate &&
                        overtimeDate <= x.EndDate,
                    cancellationToken);

        if (originalPeriod == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "The original payroll period for this overtime " +
                    "could not be identified.");
        }


        // =========================================================
        // (8) Original payroll for that employee/period is Paid
        // =========================================================

        var originalPayrollPaid =
            await _context.Payrolls
                .AsNoTracking()
                .AnyAsync(
                    x =>
                        x.EmployeeId ==
                            overtime.EmployeeId &&
                        x.PayrollPeriodId ==
                            originalPeriod.Id &&
                        x.Status ==
                            PayrollStatus.Paid,
                    cancellationToken);

        if (!originalPayrollPaid)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "The original payroll for the overtime period must " +
                    "be Paid before an overtime-linked adjustment can " +
                    "be created.");
        }


        // =========================================================
        // (10) Target period starts strictly after the original
        // =========================================================

        if (targetPeriod.StartDate <=
            originalPeriod.EndDate)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "The target payroll period must start strictly " +
                    "after the original overtime payroll period.");
        }


        // =========================================================
        // (11) Existing target payroll must be Calculated only
        // =========================================================

        var targetPayroll =
            await _context.Payrolls
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x =>
                        x.EmployeeId ==
                            overtime.EmployeeId &&
                        x.PayrollPeriodId ==
                            targetPeriod.Id,
                    cancellationToken);

        if (targetPayroll != null &&
            targetPayroll.Status !=
                PayrollStatus.Calculated)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    $"Payroll for the target period must be in " +
                    $"Calculated status (found: " +
                    $"{targetPayroll.Status}).");
        }


        // =========================================================
        // Create
        // =========================================================

        var entity =
            new PayrollAdjustment
            {
                EmployeeId =
                    overtime.EmployeeId,

                PayrollPeriodId =
                    targetPeriod.Id,

                SalaryComponentId =
                    overtimeComponent.Id,

                Type =
                    AdjustmentType.Bonus,

                Title =
                    title,

                Notes =
                    dto.Notes,

                Amount =
                    overtime.Amount,

                IsApplied =
                    false,

                SourceOvertimeId =
                    overtime.Id
            };


        // =========================================================
        // Atomic unit: adjustment row + audit row share ONE
        // transaction on the scoped ApplicationDbContext (see the
        // ordinary Create above).
        // =========================================================

        await using var transaction =
            await _context.Database
                .BeginTransactionAsync(
                    cancellationToken);

        try
        {
            await _context.PayrollAdjustments
                .AddAsync(
                    entity,
                    cancellationToken);

            try
            {
                await _context.SaveChangesAsync(
                    cancellationToken);
            }
            catch (DbUpdateException ex)
                when (IsDuplicateKeyViolation(ex))
            {
                // A concurrent writer won the unique-index race. The failed
                // save never reached the store, so removing the Added entity
                // simply detaches it.
                _context.PayrollAdjustments
                    .Remove(entity);

                var nowExists =
                    await _context.PayrollAdjustments
                        .AsNoTracking()
                        .AnyAsync(
                            x =>
                                x.SourceOvertimeId ==
                                overtimeId,
                            cancellationToken);

                if (nowExists)
                {
                    // Nothing was written; disposing the open transaction
                    // rolls it back.
                    return Result<PayrollAdjustmentDto>
                        .Failure(
                            "An adjustment already exists for this overtime record.");
                }

                throw;
            }


            // =========================================================
            // Audit (P3-B: created before the commit, see above)
            // =========================================================

            await _auditService.LogAsync(
                "Create",
                "PayrollAdjustment",
                entity.Id.ToString(),
                null,
                new
                {
                    entity.EmployeeId,
                    entity.PayrollPeriodId,
                    entity.SalaryComponentId,
                    entity.Type,
                    entity.Title,
                    entity.Notes,
                    entity.Amount,
                    entity.IsApplied,
                    entity.SourceOvertimeId
                },
                cancellationToken);


            await transaction.CommitAsync(
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }


        // =========================================================
        // Reload
        // =========================================================

        var result =
            await _context.PayrollAdjustments
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.PayrollPeriod)
                .Include(x => x.SalaryComponent)
                .FirstAsync(
                    x => x.Id == entity.Id,
                    cancellationToken);


        return Result<PayrollAdjustmentDto>
            .Succeeded(
                _mapper.Map<PayrollAdjustmentDto>(result));
    }


    // =========================================================
    // SQL Server duplicate-key detection (error numbers 2601 /
    // 2627) - same pattern as LeaveCarryForwardGenerator.
    // =========================================================

    private const int UniqueIndexViolationNumber = 2601;

    private const int UniqueConstraintViolationNumber = 2627;

    private static bool IsDuplicateKeyViolation(
        Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                (sqlException.Number ==
                    UniqueIndexViolationNumber ||
                 sqlException.Number ==
                    UniqueConstraintViolationNumber))
            {
                return true;
            }
        }

        return false;
    }


    public async Task<Result<BatchAdjustmentResultDto>>
       CreateBatchAsync(
           CreatePayrollAdjustmentForAllEmployeesDto dto,
           CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validation
        // =========================================================

        if (dto == null)
        {
            return Result<BatchAdjustmentResultDto>
                .Failure(
                    "Adjustment data is required.");
        }

        var validationResult =
            await _batchValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!validationResult.IsValid)
        {
            return Result<BatchAdjustmentResultDto>
                .Failure(
                    string.Join(
                        " ",
                        validationResult.Errors
                            .Select(x => x.ErrorMessage)
                            .Distinct()));
        }


        // =========================================================
        // Payroll Period
        // =========================================================

        var period =
            await _context.PayrollPeriods
                .FirstOrDefaultAsync(
                    x => x.Id == dto.PayrollPeriodId,
                    cancellationToken);

        if (period == null)
        {
            return Result<BatchAdjustmentResultDto>
                .Failure(
                    "Payroll period not found.");
        }

        if (period.Status == PayrollPeriodStatus.Closed)
        {
            return Result<BatchAdjustmentResultDto>
                .Failure(
                    "Cannot create adjustments for a closed payroll period.");
        }


        // =========================================================
        // Salary Component
        // =========================================================

        if (dto.SalaryComponentId.HasValue)
        {
            var salaryComponentExists =
                await _context.SalaryComponents
                    .AnyAsync(
                        x => x.Id == dto.SalaryComponentId.Value,
                        cancellationToken);

            if (!salaryComponentExists)
            {
                return Result<BatchAdjustmentResultDto>
                    .Failure(
                        "Salary component not found.");
            }
        }


        // =========================================================
        // Target Employees
        // =========================================================

        List<int> targetEmployeeIds;

        if (dto.TargetingMode ==
            PayrollAdjustmentTargetingMode.AllActiveEmployees)
        {
            targetEmployeeIds =
                await _context.Employees
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .Select(x => x.Id)
                    .ToListAsync(cancellationToken);
        }

        else
        {
            var distinctRequestedIds =
                dto.EmployeeIds!
                    .Distinct()
                    .ToList();

            var eligibleRequestedIds =
                await _context.Employees
                    .AsNoTracking()
                    .Where(x =>
                        distinctRequestedIds.Contains(x.Id) &&
                        x.IsActive)
                    .Select(x => x.Id)
                    .ToListAsync(cancellationToken);

            var ineligibleIds =
                distinctRequestedIds
                    .Except(eligibleRequestedIds)
                    .ToList();

            if (ineligibleIds.Count > 0)
            {
                return Result<BatchAdjustmentResultDto>
                    .Failure(
                        "Some selected employees were not found or are not eligible: " +
                        string.Join(", ", ineligibleIds));
            }

            targetEmployeeIds = distinctRequestedIds;
        }

        if (targetEmployeeIds.Count == 0)
        {
            return Result<BatchAdjustmentResultDto>
                .Failure(
                    "No eligible employees found.");
        }


        // =========================================================
        // Existing Adjustments
        // =========================================================

        var existingEmployeeIds =
            await _context.PayrollAdjustments
                .AsNoTracking()
                .Where(x =>
                    x.PayrollPeriodId ==
                        dto.PayrollPeriodId &&

                    targetEmployeeIds.Contains(
                        x.EmployeeId) &&

                    x.Title ==
                        dto.Title &&

                    x.Type ==
                        dto.Type &&

                    !x.IsApplied)
                .Select(x => x.EmployeeId)
                .ToListAsync(
                    cancellationToken);


        var existingIds =
            existingEmployeeIds.ToHashSet();


        var createdEmployeeIds =
            targetEmployeeIds
                .Where(x => !existingIds.Contains(x))
                .ToList();

        var skippedEmployeeIds =
            targetEmployeeIds
                .Where(x => existingIds.Contains(x))
                .ToList();


        // =========================================================
        // Create Adjustments
        // =========================================================

        var entities =
            new List<PayrollAdjustment>();


        foreach (var employeeId in createdEmployeeIds)
        {
            entities.Add(
                new PayrollAdjustment
                {
                    EmployeeId =
                        employeeId,

                    PayrollPeriodId =
                        dto.PayrollPeriodId,

                    SalaryComponentId =
                        dto.SalaryComponentId,

                    Type =
                        dto.Type,

                    Title =
                        dto.Title,

                    Notes =
                        dto.Notes,

                    Amount =
                        dto.Amount,

                    IsApplied =
                        false
                });
        }


        // =========================================================
        // Save
        // =========================================================

        if (entities.Count > 0)
        {
            // =====================================================
            // Atomic unit: ALL batch rows + the summary audit row
            // share ONE transaction on the scoped ApplicationDbContext
            // (see the ordinary Create above). A failure at any point
            // leaves no partial financial and no audit record.
            // =====================================================

            await using var transaction =
                await _context.Database
                    .BeginTransactionAsync(
                        cancellationToken);

            try
            {
                await _context.PayrollAdjustments
                    .AddRangeAsync(
                        entities,
                        cancellationToken);

                await _context.SaveChangesAsync(
                    cancellationToken);


                // =====================================================
                // Audit (P3-B: batch creation is audited too)
                // =====================================================
                //
                // One summary entry per successful batch, written
                // BEFORE the commit but inside the same transaction.
                //

                await _auditService.LogAsync(
                    "Create",
                    "PayrollAdjustment",
                    null,
                    null,
                    new
                    {
                        Batch = true,
                        dto.PayrollPeriodId,
                        dto.SalaryComponentId,
                        dto.Type,
                        dto.Title,
                        dto.Notes,
                        dto.Amount,
                        CreatedCount = entities.Count,
                        CreatedIds =
                            entities
                                .Select(x => x.Id)
                                .ToList()
                    },
                    cancellationToken);


                await transaction.CommitAsync(
                    cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(
                    cancellationToken);

                throw;
            }
        }


        // =========================================================
        // Reload
        // =========================================================

        var ids =
            entities
                .Select(x => x.Id)
                .ToList();

        var createdEntities =
            ids.Count == 0
                ? new List<PayrollAdjustment>()
                : await _context.PayrollAdjustments
                    .AsNoTracking()
                    .Include(x => x.Employee)
                        .ThenInclude(x => x.User)
                    .Include(x => x.PayrollPeriod)
                    .Include(x => x.SalaryComponent)
                    .Where(x =>
                        ids.Contains(x.Id))
                    .ToListAsync(
                        cancellationToken);


        // =========================================================
        // Result
        // =========================================================

        var data =
            new BatchAdjustmentResultDto
            {
                TargetingMode =
                    dto.TargetingMode,

                RequestedCount =
                    targetEmployeeIds.Count,

                SkippedDuplicateCount =
                    skippedEmployeeIds.Count,

                CreatedCount =
                    createdEntities.Count,

                Created =
                    _mapper.Map<
                        List<PayrollAdjustmentDto>>(
                        createdEntities),

                Skipped =
                    skippedEmployeeIds
                        .Select(x =>
                            new BatchAdjustmentSkipDto
                            {
                                EmployeeId = x,

                                Reason =
                                    "An unapplied adjustment with this title/type already exists for this payroll period."
                            })
                        .ToList()
            };


        var message =
            $"{data.CreatedCount} adjustment(s) created, " +
            $"{data.SkippedDuplicateCount} skipped.";


        return Result<BatchAdjustmentResultDto>
            .Succeeded(
                data,
                message);
    }


    public async Task<Result<PayrollAdjustmentDto>> UpdateAsync(int id,
        UpdatePayrollAdjustmentDto dto,
        CancellationToken cancellationToken)
    {
        var entity =
            await _context.PayrollAdjustments
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (entity == null)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Payroll adjustment not found.");
        }

        if (entity.IsApplied)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "Applied adjustment cannot be modified.");
        }

        // =========================================================
        // P3-B: linked adjustments keep the stored overtime amount
        // =========================================================

        if (entity.SourceOvertimeId.HasValue &&
            dto.Amount.HasValue &&
            dto.Amount.Value != entity.Amount)
        {
            return Result<PayrollAdjustmentDto>
                .Failure(
                    "The amount of an overtime-linked adjustment " +
                    "cannot be changed.");
        }

        var oldValues = new
        {
            entity.EmployeeId,
            entity.PayrollPeriodId,
            entity.SalaryComponentId,
            entity.Type,
            entity.Title,
            entity.Notes,
            entity.Amount,
            entity.IsApplied
        };

        if (dto.Title != null)
            entity.Title = dto.Title;

        if (dto.Notes != null)
            entity.Notes = dto.Notes;

        if (dto.Type.HasValue)
            entity.Type = dto.Type.Value;

        if (dto.Amount.HasValue)
        {
            if (dto.Amount.Value <= 0)
            {
                return Result<PayrollAdjustmentDto>
                    .Failure(
                        "Adjustment amount must be greater than zero.");
            }

            entity.Amount = dto.Amount.Value;
        }

        var newValues = new
        {
            entity.EmployeeId,
            entity.PayrollPeriodId,
            entity.SalaryComponentId,
            entity.Type,
            entity.Title,
            entity.Notes,
            entity.Amount,
            entity.IsApplied
        };

        // =========================================================
        // Atomic unit: the update + its audit row share ONE
        // transaction on the scoped ApplicationDbContext (see the
        // ordinary Create above).
        // =========================================================

        await using var transaction =
            await _context.Database
                .BeginTransactionAsync(
                    cancellationToken);

        try
        {
            await _context.SaveChangesAsync(
                cancellationToken);

            await _auditService.LogAsync(
                "Update",
                "PayrollAdjustment",
                entity.Id.ToString(),
                oldValues,
                newValues);

            await transaction.CommitAsync(
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }

        var result =
            await _context.PayrollAdjustments
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.PayrollPeriod)
                .FirstAsync(
                    x => x.Id == id,
                    cancellationToken);

        return Result<PayrollAdjustmentDto>
            .Succeeded(
                _mapper.Map<PayrollAdjustmentDto>(result));
    }





    public async Task<Result> DeleteAsync(int id,
     CancellationToken cancellationToken = default)
    {
        var adjustment =
            await _context.PayrollAdjustments
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (adjustment == null)
        {
            return Result.Failure(
                "Payroll adjustment not found.");
        }
        if (adjustment.IsApplied)
        {
            return Result.Failure(
                "Applied adjustment cannot be deleted.");
        }

        var oldValues = new
        {
            adjustment.EmployeeId,
            adjustment.PayrollPeriodId,
            adjustment.SalaryComponentId,
            adjustment.Type,
            adjustment.Title,
            adjustment.Notes,
            adjustment.Amount,
            adjustment.IsApplied
        };


        _context.PayrollAdjustments
            .Remove(adjustment);


        // =========================================================
        // Atomic unit: the delete + its audit row share ONE
        // transaction on the scoped ApplicationDbContext (see the
        // ordinary Create above).
        // =========================================================

        await using var transaction =
            await _context.Database
                .BeginTransactionAsync(
                    cancellationToken);


        try
        {
            await _context.SaveChangesAsync(
                cancellationToken);


            await _auditService.LogAsync(
                "Delete",
                "PayrollAdjustment",
                id.ToString(),
                oldValues,
                null);


            await transaction.CommitAsync(
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }


        return Result.Succeeded(
            "Payroll adjustment deleted successfully.");
    }
}