using AutoMapper;
using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Interfaces;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.Services;

public class EmployeeLoanService : IEmployeeLoanService
{
    // =========================================================
    // Default Title
    // =========================================================
    //
    // The Create Loan UI allows the Title to be cleared.
    // When Title is null, empty, or whitespace-only the service
    // applies this default before validation and persistence.
    //
    // =========================================================

    public const string DefaultLoanTitle = "Employee Loan";

    // decimal(18,2) column maximum and DateOnly year 9999 limit.
    private const decimal MaxLoanAmount = 999999999999999999.99m;
    private const long MaxMonthIndex = 9999L * 12 + 11;

    private readonly IApplicationDbContext _context;
    private readonly IMapper _mapper;
    private readonly IAuditService _auditService;
    private readonly IValidator<CreateEmployeeLoanDto> _createValidator;
    private readonly IValidator<UpdateEmployeeLoanDto> _updateValidator;
    private readonly IValidator<CreateEarlyRepaymentDto> _earlyRepaymentValidator;

    public EmployeeLoanService(
        IApplicationDbContext context,
        IMapper mapper,
        IAuditService auditService,
        IValidator<CreateEmployeeLoanDto> createValidator,
        IValidator<UpdateEmployeeLoanDto> updateValidator,
        IValidator<CreateEarlyRepaymentDto> earlyRepaymentValidator)
    {
        _context = context;
        _mapper = mapper;
        _auditService = auditService;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _earlyRepaymentValidator = earlyRepaymentValidator;
    }

    public async Task<Result<EmployeeLoanDto>> CreateAsync(
     CreateEmployeeLoanDto dto,
     CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validation
        // =========================================================

        var createValidation =
            await _createValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!createValidation.IsValid)
        {
            return Result<EmployeeLoanDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }


        // =========================================================
        // Employee
        // =========================================================

        var employeeExists =
            await _context.Employees
                .AnyAsync(
                    x => x.Id == dto.EmployeeId &&
                         x.IsActive,
                    cancellationToken);

        if (!employeeExists)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Active employee not found.");
        }


        // =========================================================
        // Validation
        // =========================================================

        var title =
            string.IsNullOrWhiteSpace(dto.Title)
                ? DefaultLoanTitle
                : dto.Title.Trim();

        if (title.Length > 200)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Loan title cannot exceed 200 characters.");
        }

        if (dto.TotalAmount <= 0)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Total loan amount must be greater than zero.");
        }

        if (dto.InstallmentAmount <= 0)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Installment amount must be greater than zero.");
        }

        if (dto.InstallmentAmount > dto.TotalAmount)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Installment amount cannot be greater than total loan amount.");
        }

        if (dto.TotalAmount > MaxLoanAmount ||
            dto.InstallmentAmount > MaxLoanAmount)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Loan amounts cannot exceed the maximum supported value.");
        }

        if (decimal.Round(dto.TotalAmount, 2) <= 0)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Total loan amount must be at least 0.01.");
        }

        if (decimal.Round(dto.InstallmentAmount, 2) <= 0)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Installment amount must be at least 0.01.");
        }


        // =========================================================
        // Calculate Installments
        // =========================================================

        var newStartDate =
            new DateOnly(
                dto.StartDate.Year,
                dto.StartDate.Month,
                1);

        var installmentCount =
            Math.Ceiling(
                dto.TotalAmount /
                dto.InstallmentAmount);

        if (installmentCount > int.MaxValue)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Number of installments exceeds the maximum supported value.");
        }

        var numberOfInstallments =
            (int)installmentCount;

        if (numberOfInstallments <= 0)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Invalid number of installments.");
        }

        var scheduleEndMonth =
            (long)newStartDate.Year * 12 +
            newStartDate.Month - 1 +
            numberOfInstallments - 1;

        if (scheduleEndMonth > MaxMonthIndex)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Loan schedule exceeds the maximum supported date range.");
        }

        var newEndDate =
            newStartDate.AddMonths(
                numberOfInstallments - 1);


        // =========================================================
        // Check Overlapping Loan
        // =========================================================

        var hasOverlappingLoan =
            await _context.EmployeeLoans
                .AsNoTracking()
                .AnyAsync(
                    x =>
                        x.EmployeeId == dto.EmployeeId &&
                        x.Status == LoanStatus.Active &&
                        x.Installments.Any(
                            i =>
                                i.DueDate >= newStartDate &&
                                i.DueDate <= newEndDate),
                    cancellationToken);

        if (hasOverlappingLoan)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Employee already has an active loan with overlapping installments.");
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
            // Create Loan
            // =====================================================

            var loan =
                new EmployeeLoan
                {
                    EmployeeId =
                        dto.EmployeeId,

                    Title =
                        title,

                    Notes =
                        string.IsNullOrWhiteSpace(dto.Notes)
                            ? null
                            : dto.Notes.Trim(),

                    TotalAmount =
                        decimal.Round(
                            dto.TotalAmount,
                            2,
                            MidpointRounding.AwayFromZero),

                    InstallmentAmount =
                        decimal.Round(
                            dto.InstallmentAmount,
                            2,
                            MidpointRounding.AwayFromZero),

                    NumberOfInstallments =
                        numberOfInstallments,

                    PaidAmount =
                        0,

                    RemainingAmount =
                        decimal.Round(
                            dto.TotalAmount,
                            2,
                            MidpointRounding.AwayFromZero),

                    StartDate =
                        newStartDate,

                    Status =
                        LoanStatus.Active
                };


            await _context.EmployeeLoans.AddAsync(
                loan,
                cancellationToken);


            // =====================================================
            // Generate Installments
            // =====================================================

            var remainingAmount =
                loan.TotalAmount;

            var installments =
                new List<EmployeeLoanInstallment>(
                    numberOfInstallments);


            for (var i = 1;
                 i <= numberOfInstallments;
                 i++)
            {
                var installmentAmount =
                    i == numberOfInstallments
                        ? remainingAmount
                        : Math.Min(
                            loan.InstallmentAmount,
                            remainingAmount);

                installmentAmount =
                    decimal.Round(
                        installmentAmount,
                        2,
                        MidpointRounding.AwayFromZero);

                if (installmentAmount <= 0)
                    break;


                var dueDate =
                    newStartDate.AddMonths(i - 1);


                var installment =
                    new EmployeeLoanInstallment
                    {
                        EmployeeLoan =
                            loan,

                        InstallmentNumber =
                            i,

                        DueDate =
                            dueDate,

                        Amount =
                            installmentAmount,

                        Status =
                            LoanInstallmentStatus.Pending,

                        PayrollAdjustmentId =
                            null,

                        PaidAt =
                            null
                    };


                installments.Add(
                    installment);


                remainingAmount -=
                    installmentAmount;
            }


            // =====================================================
            // Validate Installments
            // =====================================================

            if (installments.Count == 0)
            {
                throw new InvalidOperationException(
                    "No loan installments were generated.");
            }


            var generatedTotal =
                decimal.Round(
                    installments.Sum(x => x.Amount),
                    2,
                    MidpointRounding.AwayFromZero);


            if (generatedTotal != loan.TotalAmount)
            {
                throw new InvalidOperationException(
                    "Generated installments total does not match loan total amount.");
            }


            loan.NumberOfInstallments =
                installments.Count;


            await _context.EmployeeLoanInstallments
                .AddRangeAsync(
                    installments,
                    cancellationToken);


            // =====================================================
            // Save
            // =====================================================

            await _context.SaveChangesAsync(
                cancellationToken);


            // =====================================================
            // Audit (inside the transaction, before commit)
            // =====================================================

            await _auditService.LogAsync(
                "Create",
                "EmployeeLoan",
                loan.Id.ToString(),
                null,
                new
                {
                    loan.EmployeeId,
                    loan.Title,
                    loan.TotalAmount,
                    loan.InstallmentAmount,
                    loan.NumberOfInstallments,
                    loan.StartDate,
                    loan.Status
                });


            // =====================================================
            // Commit
            // =====================================================

            await transaction.CommitAsync(
                cancellationToken);


            // =====================================================
            // Reload
            // =====================================================

            var result =
                await _context.EmployeeLoans
                    .AsNoTracking()
                    .Include(x => x.Employee)
                        .ThenInclude(x => x.User)
                    .Include(x => x.Installments)
                    .FirstAsync(
                        x => x.Id == loan.Id,
                        cancellationToken);


            return Result<EmployeeLoanDto>.Succeeded(
                _mapper.Map<EmployeeLoanDto>(result));
        }
        catch
        {
            // لا نحاول Rollback بعد Commit
            if (transaction.GetDbTransaction().Connection != null)
            {
                await transaction.RollbackAsync(
                    cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result<EmployeeLoanDto>> UpdateAsync(int id,
        UpdateEmployeeLoanDto dto,
        CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validation
        // =========================================================

        var updateValidation =
            await _updateValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!updateValidation.IsValid)
        {
            return Result<EmployeeLoanDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }


        // =========================================================
        // Get Loan
        // =========================================================

        var loan =
            await _context.EmployeeLoans
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.Installments)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (loan == null)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Employee loan not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (loan.Status == LoanStatus.Completed)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Completed loan cannot be modified.");
        }

        if (loan.Status == LoanStatus.Cancelled)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Cancelled loan cannot be modified.");
        }


        // =========================================================
        // Validation
        // =========================================================

        if (dto.Title != null &&
            string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<EmployeeLoanDto>.Failure(
                "Loan title cannot be empty.");
        }


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            loan.Title,
            loan.Notes,
            loan.TotalAmount,
            loan.InstallmentAmount,
            loan.NumberOfInstallments,
            loan.StartDate,
            loan.Status
        };


        // =========================================================
        // Partial Update
        // =========================================================

        if (dto.Title != null)
        {
            loan.Title =
                dto.Title.Trim();
        }


        if (dto.Notes != null)
        {
            loan.Notes =
                string.IsNullOrWhiteSpace(dto.Notes)
                    ? null
                    : dto.Notes.Trim();
        }


        // =========================================================
        // New Values
        // =========================================================

        var newValues = new
        {
            loan.Title,
            loan.Notes,
            loan.TotalAmount,
            loan.InstallmentAmount,
            loan.NumberOfInstallments,
            loan.StartDate,
            loan.Status
        };


        // =========================================================
        // Save
        // =========================================================

        await _context.SaveChangesAsync(
            cancellationToken);


        // =========================================================
        // Audit
        // =========================================================

        await _auditService.LogAsync(
            "Update",
            "EmployeeLoan",
            loan.Id.ToString(),
            oldValues,
            newValues);


        // =========================================================
        // Reload
        // =========================================================

        var result =
            await _context.EmployeeLoans
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.Installments)
                .FirstAsync(
                    x => x.Id == id,
                    cancellationToken);


        return Result<EmployeeLoanDto>.Succeeded(
            _mapper.Map<EmployeeLoanDto>(result));
    }

    public async Task<Result<EmployeeLoanDto>> GetByIdAsync(
      int id,
      CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Get Loan
        // =========================================================

        var loan =
       await _context.EmployeeLoans
           .AsNoTracking()

           .Include(x => x.Employee)
               .ThenInclude(x => x.User)

           .Include(x => x.CancelledByUser)

           .Include(x => x.SuspendedByUser)

           .Include(x => x.Installments)

           .FirstOrDefaultAsync(
               x => x.Id == id,
               cancellationToken);

        // =========================================================
        // Not Found
        // =========================================================

        if (loan == null)
        {
            return Result<EmployeeLoanDto>.Failure(
                "Employee loan not found.");
        }

        // =========================================================
        // Map
        // =========================================================

        var dto =
            _mapper.Map<EmployeeLoanDto>(
                loan);

        // =========================================================
        // Order Installments
        // =========================================================

        dto.Installments =
            dto.Installments
                .OrderBy(x => x.DueDate)
                .ThenBy(x => x.InstallmentNumber)
                .ToList();

        // =========================================================
        // Result
        // =========================================================

        return Result<EmployeeLoanDto>.Succeeded(
            dto);
    }

    public async Task<Result<PagedResult<EmployeeLoanDto>>> GetAllAsync(
      EmployeeLoanFilterDto filter,
      PagedRequest request,
      CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Normalize Request
        // =========================================================

        var pageNumber =
            request.PageNumber <= 0
                ? 1
                : request.PageNumber;

        var pageSize =
            request.PageSize <= 0
                ? 20
                : Math.Min(request.PageSize, 100);


        // =========================================================
        // Validate Month / Year
        // =========================================================

        if (filter.StartMonth is < 1 or > 12)
        {
            return Result<PagedResult<EmployeeLoanDto>>.Failure(
                "Start month must be between 1 and 12.");
        }

        if (filter.InstallmentMonth is < 1 or > 12)
        {
            return Result<PagedResult<EmployeeLoanDto>>.Failure(
                "Installment month must be between 1 and 12.");
        }


        // =========================================================
        // Query
        // =========================================================

        var query =
        _context.EmployeeLoans
            .AsNoTracking()

            // Employee + User
            .Include(x => x.Employee)
                .ThenInclude(x => x.User)

            // Cancellation User
            .Include(x => x.CancelledByUser)

            // Suspension User
            .Include(x => x.SuspendedByUser)

            // Installments
            .Include(x => x.Installments)

            .AsQueryable();


        // =========================================================
        // Employee
        // =========================================================

        if (filter.EmployeeId.HasValue)
        {
            query =
                query.Where(x =>
                    x.EmployeeId ==
                    filter.EmployeeId.Value);
        }


        // =========================================================
        // Loan Status
        // =========================================================

        if (filter.Status.HasValue)
        {
            query =
                query.Where(x =>
                    x.Status ==
                    filter.Status.Value);
        }


        // =========================================================
        // Loan Title
        // =========================================================

        if (!string.IsNullOrWhiteSpace(filter.Title))
        {
            var title =
                filter.Title.Trim();

            query =
                query.Where(x =>
                    x.Title.Contains(title));
        }


        // =========================================================
        // Search (Title + Employee Name)
        // =========================================================

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search =
                request.Search.Trim().ToLower();

            query =
                query.Where(x =>
                    x.Title.ToLower().Contains(search) ||
                    x.Employee.User.FullName.ToLower().Contains(search));
        }


        // =========================================================
        // Loan Start Year
        // =========================================================

        if (filter.StartYear.HasValue)
        {
            query =
                query.Where(x =>
                    x.StartDate.Year ==
                    filter.StartYear.Value);
        }


        // =========================================================
        // Loan Start Month
        // =========================================================

        if (filter.StartMonth.HasValue)
        {
            query =
                query.Where(x =>
                    x.StartDate.Month ==
                    filter.StartMonth.Value);
        }


        // =========================================================
        // Installment Year
        // =========================================================

        if (filter.InstallmentYear.HasValue)
        {
            query =
                query.Where(x =>
                    x.Installments.Any(i =>
                        i.DueDate.Year ==
                        filter.InstallmentYear.Value));
        }


        // =========================================================
        // Installment Month
        // =========================================================

        if (filter.InstallmentMonth.HasValue)
        {
            query =
                query.Where(x =>
                    x.Installments.Any(i =>
                        i.DueDate.Month ==
                        filter.InstallmentMonth.Value));
        }


        // =========================================================
        // Installment Status
        // =========================================================

        if (filter.InstallmentStatus.HasValue)
        {
            query =
                query.Where(x =>
                    x.Installments.Any(i =>
                        i.Status ==
                        filter.InstallmentStatus.Value));
        }


        // =========================================================
        // Total Count
        // =========================================================

        var totalCount =
            await query.CountAsync(
                cancellationToken);


        // =========================================================
        // Pagination
        // =========================================================

        var loans =
            await query
                .OrderByDescending(x => x.StartDate)
                .ThenByDescending(x => x.Id)
                .Skip(
                    (pageNumber - 1) *
                    pageSize)
                .Take(pageSize)
                .ToListAsync(
                    cancellationToken);


        // =========================================================
        // Map
        // =========================================================

        var items =
            _mapper.Map<List<EmployeeLoanDto>>(
                loans);


        // =========================================================
        // Result
        // =========================================================

        var result =
            new PagedResult<EmployeeLoanDto>
            {
                Items = items,

                TotalCount =
                    totalCount,

                PageNumber =
                    pageNumber,

                PageSize =
                    pageSize
            };


        return Result<PagedResult<EmployeeLoanDto>>.Succeeded(
            result);
    }


    public async Task<Result> CancelAsync(int id, string userId, string? reason,
     CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Failure(
                "User ID is required.");
        }


        if (reason != null &&
            reason.Trim().Length > 1000)
        {
            return Result.Failure(
                "Cancellation reason cannot exceed 1000 characters.");
        }


        // =========================================================
        // Get Loan
        // =========================================================

        var loan =
            await _context.EmployeeLoans
                .Include(x => x.Installments)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (loan == null)
        {
            return Result.Failure(
                "Employee loan not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (loan.Status == LoanStatus.Cancelled)
        {
            return Result.Failure(
                "Employee loan is already cancelled.");
        }

        if (loan.Status == LoanStatus.Completed)
        {
            return Result.Failure(
                "Completed loan cannot be cancelled.");
        }


        // =========================================================
        // Paid Installments
        // =========================================================

        var hasPaidInstallments =
            loan.Installments.Any(
                x => x.Status == LoanInstallmentStatus.Paid);

        if (hasPaidInstallments)
        {
            return Result.Failure(
                "Loan cannot be cancelled because it has paid installments.");
        }


        // =========================================================
        // Applied Installments
        // =========================================================

        var hasAppliedInstallments =
            loan.Installments.Any(
                x => x.Status == LoanInstallmentStatus.Applied);

        if (hasAppliedInstallments)
        {
            return Result.Failure(
                "Loan cannot be cancelled because one or more installments are already applied to payroll.");
        }


        // =========================================================
        // Early Repayment (AD-17)
        // =========================================================
        //
        // Cancellation is blocked while early-repaid principal
        // exists. No refund workflow is approved (AD-17 carve-out
        // would require separate authorization).
        //

        if (loan.EarlyPaidAmount > 0)
        {
            return Result.Failure(
                "Loan cannot be cancelled because it has early repayment amounts.");
        }


        // =========================================================
        // Transaction
        // =========================================================

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var oldValues = new
            {
                loan.Status,
                loan.PaidAmount,
                loan.PaidInstallments,
                loan.RemainingAmount
            };


            // =====================================================
            // Cancel Pending Installments
            // =====================================================

            foreach (var installment in loan.Installments)
            {
                if (installment.Status ==
                    LoanInstallmentStatus.Pending)
                {
                    installment.Status =
                        LoanInstallmentStatus.Cancelled;
                }
            }


            // =====================================================
            // Cancel Loan
            // =====================================================

            var cancelledAt = DateTime.UtcNow;

            loan.Status =
                LoanStatus.Cancelled;

            loan.CancelledAt =
                cancelledAt;

            loan.CancelledByUserId =
                userId;

            loan.CancellationReason =
                string.IsNullOrWhiteSpace(reason)
                    ? null
                    : reason.Trim();


            // =====================================================
            // Audit
            // =====================================================

            await _auditService.LogAsync(
                "Cancel",
                "EmployeeLoan",
                loan.Id.ToString(),
                oldValues,
                new
                {
                    loan.Status,
                    loan.CancelledAt,
                    loan.CancelledByUserId,
                    loan.CancellationReason
                });


            // =====================================================
            // Save
            // =====================================================

            await _context.SaveChangesAsync(
                cancellationToken);


            await transaction.CommitAsync(
                cancellationToken);


            return Result.Succeeded(
                "Employee loan cancelled successfully.");
        }
        catch
        {
            await transaction.RollbackAsync(
                cancellationToken);

            throw;
        }
    }

    public async Task<Result> SuspendAsync(
     int id,
     string userId,
     string reason,
     CancellationToken cancellationToken = default)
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
        // Validate Reason
        // =========================================================

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(
                "Suspension reason is required.");
        }

        if (reason.Trim().Length > 1000)
        {
            return Result.Failure(
                "Suspension reason cannot exceed 1000 characters.");
        }


        // =========================================================
        // Get Loan
        // =========================================================

        var loan =
            await _context.EmployeeLoans
                .Include(x => x.Installments)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (loan == null)
        {
            return Result.Failure(
                "Employee loan not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (loan.Status == LoanStatus.Suspended)
        {
            return Result.Failure(
                "Employee loan is already suspended.");
        }


        if (loan.Status == LoanStatus.Completed)
        {
            return Result.Failure(
                "Completed loan cannot be suspended.");
        }


        if (loan.Status == LoanStatus.Cancelled)
        {
            return Result.Failure(
                "Cancelled loan cannot be suspended.");
        }


        if (loan.Status != LoanStatus.Active)
        {
            return Result.Failure(
                "Only active loans can be suspended.");
        }


        // =========================================================
        // Check Applied Installments
        // =========================================================
        //
        // Applied means that the installment has already been
        // included in a generated payroll.
        //
        // We do not allow suspension after that point.
        //
        // =========================================================

        var hasAppliedInstallments =
            loan.Installments.Any(
                x =>
                    x.Status ==
                    LoanInstallmentStatus.Applied);


        if (hasAppliedInstallments)
        {
            return Result.Failure(
                "Loan cannot be suspended because one or more " +
                "installments are already applied to payroll.");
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
            // Old Values
            // =====================================================

            var oldValues = new
            {
                loan.Status,
                loan.SuspendedAt,
                loan.SuspendedByUserId,
                loan.SuspensionReason
            };


            // =====================================================
            // Suspend Loan
            // =====================================================

            var suspendedAt =
                DateTime.UtcNow;


            loan.Status =
                LoanStatus.Suspended;

            loan.SuspendedAt =
                suspendedAt;

            loan.SuspendedByUserId =
                userId;

            loan.SuspensionReason =
                reason.Trim();


            // =====================================================
            // Audit
            // =====================================================

            await _auditService.LogAsync(
                "Suspend",
                "EmployeeLoan",
                loan.Id.ToString(),
                oldValues,
                new
                {
                    loan.Status,
                    loan.SuspendedAt,
                    loan.SuspendedByUserId,
                    loan.SuspensionReason
                });


            // =====================================================
            // Save
            // =====================================================

            await _context.SaveChangesAsync(
                cancellationToken);


            // =====================================================
            // Commit
            // =====================================================

            await transaction.CommitAsync(
                cancellationToken);


            return Result.Succeeded(
                "Employee loan suspended successfully.");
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

    public async Task<Result> ResumeAsync(
       int id,
       CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Get Loan
        // =========================================================

        var loan =
            await _context.EmployeeLoans
                .Include(x => x.Installments)
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (loan == null)
        {
            return Result.Failure(
                "Employee loan not found.");
        }


        // =========================================================
        // Validate Status
        // =========================================================

        if (loan.Status == LoanStatus.Active)
        {
            return Result.Failure(
                "Employee loan is already active.");
        }

        if (loan.Status == LoanStatus.Completed)
        {
            return Result.Failure(
                "Completed loan cannot be resumed.");
        }

        if (loan.Status == LoanStatus.Cancelled)
        {
            return Result.Failure(
                "Cancelled loan cannot be resumed.");
        }

        if (loan.Status != LoanStatus.Suspended)
        {
            return Result.Failure(
                "Only suspended loans can be resumed.");
        }


        // =========================================================
        // Get Skipped Installments
        // =========================================================
        //
        // AD-18 (successor exclusion): a Skipped installment that
        // was already replaced by an earlier resume cycle (any row
        // links to it through RescheduledFromInstallmentId) must
        // never be replaced again - multi-cycle resumes would
        // otherwise double-replace it.
        //

        var skippedInstallments =
            loan.Installments
                .Where(x =>
                    x.Status ==
                    LoanInstallmentStatus.Skipped &&
                    !loan.Installments.Any(s =>
                        s.RescheduledFromInstallmentId == x.Id))
                .OrderBy(x => x.InstallmentNumber)
                .ToList();


        // =========================================================
        // No Skipped Installments
        // =========================================================

        if (skippedInstallments.Count == 0)
        {
            var oldStatus =
                loan.Status;

            loan.Status =
                LoanStatus.Active;


            await _auditService.LogAsync(
                "Resume",
                "EmployeeLoan",
                loan.Id.ToString(),
                new
                {
                    Status = oldStatus
                },
                new
                {
                    Status = loan.Status,
                    RescheduledInstallments = 0
                });


            await _context.SaveChangesAsync(
                cancellationToken);


            return Result.Succeeded(
                "Employee loan resumed successfully.");
        }


        // =========================================================
        // Get Occupied Dates From Other Loans
        // =========================================================

        var occupiedDates =
            await _context.EmployeeLoanInstallments
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeLoan.EmployeeId ==
                        loan.EmployeeId &&

                    x.EmployeeLoanId !=
                        loan.Id &&

                    x.EmployeeLoan.Status !=
                        LoanStatus.Cancelled &&

                    (
                        x.Status ==
                            LoanInstallmentStatus.Pending ||

                        x.Status ==
                            LoanInstallmentStatus.Applied ||
                        x.Status ==
                            LoanInstallmentStatus.Skipped ||

                        x.Status ==
                            LoanInstallmentStatus.Paid
                    ))
                .Select(x => x.DueDate)
                .ToListAsync(
                    cancellationToken);


        // =========================================================
        // Used Months
        // =========================================================

        var usedMonths =
            occupiedDates
                .Select(x =>
                    new DateOnly(
                        x.Year,
                        x.Month,
                        1))
                .ToHashSet();


        // =========================================================
        // Find Last Scheduled Installment
        // =========================================================
        //
        // IMPORTANT:
        // Skipped installments are historical records.
        // They must NOT be reused or considered scheduled.
        //
        // Replacement installments will start after the last
        // currently scheduled installment.
        // =========================================================

        var lastScheduledInstallment =
            loan.Installments
                .Where(x =>
                    x.Status !=
                        LoanInstallmentStatus.Skipped &&

                    x.Status !=
                        LoanInstallmentStatus.Cancelled)
                .OrderByDescending(x => x.DueDate)
                .FirstOrDefault();


        DateOnly candidateDate;


        if (lastScheduledInstallment != null)
        {
            candidateDate =
                new DateOnly(
                    lastScheduledInstallment.DueDate.Year,
                    lastScheduledInstallment.DueDate.Month,
                    1)
                .AddMonths(1);
        }
        else
        {
            candidateDate =
                new DateOnly(
                    loan.StartDate.Year,
                    loan.StartDate.Month,
                    1)
                .AddMonths(1);
        }


        // =========================================================
        // Next Installment Number
        // =========================================================
        //
        // DO NOT reuse the number of the skipped installment.
        //
        // Example:
        //
        // #1 Skipped
        // #2 Pending
        // #3 Pending
        //
        // Replacement:
        //
        // #4 Pending
        //
        // This preserves the history and avoids the unique index
        // violation on:
        //
        // EmployeeLoanId + InstallmentNumber
        // =========================================================

        var nextInstallmentNumber =
            loan.Installments
                .Select(x => x.InstallmentNumber)
                .DefaultIfEmpty(0)
                .Max() + 1;


        // =========================================================
        // Old Values
        // =========================================================

        var oldValues = new
        {
            Status =
                loan.Status,

            SkippedInstallments =
                skippedInstallments
                    .Select(x => new
                    {
                        x.Id,
                        x.InstallmentNumber,
                        x.DueDate,
                        x.Amount,
                        x.Status
                    })
                    .ToList()
        };


        // =========================================================
        // Transaction
        // =========================================================

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var newInstallments =
                new List<EmployeeLoanInstallment>();


            // =====================================================
            // Create Replacement Installments
            // =====================================================

            foreach (var skippedInstallment in
                     skippedInstallments)
            {
                // -------------------------------------------------
                // Find First Available Month
                // -------------------------------------------------

                while (usedMonths.Contains(
                    candidateDate))
                {
                    candidateDate =
                        candidateDate.AddMonths(1);
                }


                // -------------------------------------------------
                // Generate New Installment Number
                // -------------------------------------------------

                var replacementNumber =
                    nextInstallmentNumber++;


                // -------------------------------------------------
                // Create Replacement Installment
                // -------------------------------------------------

                var newInstallment =
                    new EmployeeLoanInstallment
                    {
                        EmployeeLoanId =
                            loan.Id,

                        InstallmentNumber =
                            replacementNumber,

                        DueDate =
                            candidateDate,

                        Amount =
                            skippedInstallment.Amount,

                        Status =
                            LoanInstallmentStatus.Pending,

                        PayrollAdjustmentId =
                            null,

                        PaidAt =
                            null,

                        RescheduledFromInstallmentId =
                            skippedInstallment.Id,

                        Notes =
                            $"Replacement installment " +
                            $"#{replacementNumber} " +
                            $"for skipped installment " +
                            $"#{skippedInstallment.InstallmentNumber} " +
                            $"originally due in " +
                            $"{skippedInstallment.DueDate:MM/yyyy} " +
                            $"for loan '{loan.Title}'."
                    };


                newInstallments.Add(
                    newInstallment);


                // -------------------------------------------------
                // Reserve Month
                // -------------------------------------------------

                usedMonths.Add(
                    candidateDate);


                // -------------------------------------------------
                // Move To Next Month
                // -------------------------------------------------

                candidateDate =
                    candidateDate.AddMonths(1);
            }


            // =====================================================
            // Add New Installments
            // =====================================================

            await _context.EmployeeLoanInstallments.AddRangeAsync(
                newInstallments,
                cancellationToken);


            // =====================================================
            // Resume Loan
            // =====================================================

            loan.Status =
                LoanStatus.Active;


            // =====================================================
            // Audit
            // =====================================================

            var newValues = new
            {
                Status =
                    loan.Status,

                RescheduledInstallments =
                    newInstallments
                        .Select(x => new
                        {
                            x.Id,
                            x.InstallmentNumber,
                            x.DueDate,
                            x.Amount,
                            x.Status,
                            x.RescheduledFromInstallmentId,
                            x.Notes
                        })
                        .ToList()
            };


            await _auditService.LogAsync(
                "Resume",
                "EmployeeLoan",
                loan.Id.ToString(),
                oldValues,
                newValues);


            // =====================================================
            // Save
            // =====================================================

            await _context.SaveChangesAsync(
                cancellationToken);


            // =====================================================
            // Commit
            // =====================================================

            await transaction.CommitAsync(
                cancellationToken);


            return Result.Succeeded(
                $"Employee loan resumed successfully. " +
                $"Created {newInstallments.Count} " +
                $"replacement installments.");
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


    // =========================================================
    // G6 Early Repayment (Rule E)
    // =========================================================
    //
    // Binding decisions (G6 consolidated design record):
    //   AD-03  G = R - SUM_A(Amount - CollectedAmount)
    //   AD-04/AD-22/AD-23  distribution (n' = min(n, ceil(G)),
    //          whole rows >= 1 before final, final fractional <= 2 dp,
    //          SUM == G exactly)
    //   AD-05  due-date inheritance (earliest originals first)
    //   AD-06/AD-11  cancel-and-replace via RescheduledFromInstallmentId
    //   AD-07  PaidEarly for full-repayment settlements
    //   AD-08  Active loans only
    //   AD-09  full repayment blocked while unresolved Applied exist
    //   AD-10/AD-21  request identity + atomic Pending -> Approved claim
    //   AD-14  overdue Pending rows eligible
    //   AD-15  0 < e <= G_before, whole integer, reject fractional
    //   AD-16  full repayment -> auto Completed
    //   AD-19  legacy pre-flight fail-closed
    //   AD-24  G_after = 0 AND R_after > 0 -> Pending neutralized Cancelled
    //   AD-25  unresolved Applied = Amount - CollectedAmount > 0
    //   C-01   only EarlyPaidAmount/RemainingAmount are written for money;
    //          PaidAmount, CollectedAmount, Applied/Paid rows untouched
    //   C-05   conditional claims (expected-prior-state predicate,
    //          affected-row equality) in the same transaction
    //   C-06   linked adjustments of re-cut rows: keep row; the
    //          payroll deduction sweep excludes them (choke-point
    //          filter in ApplyAdjustmentsAsync)
    //
    // =========================================================


    public async Task<Result<EarlyRepaymentDto>> CreateEarlyRepaymentAsync(
        int loanId,
        CreateEarlyRepaymentDto dto,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var validation =
            await _earlyRepaymentValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!validation.IsValid)
        {
            return Result<EarlyRepaymentDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    validation.Errors.Select(x => x.ErrorMessage)));
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<EarlyRepaymentDto>.Failure(
                "User ID is required.");
        }


        var loan =
            await _context.EmployeeLoans
                .AsNoTracking()
                .Include(x => x.Installments)
                .FirstOrDefaultAsync(
                    x => x.Id == loanId,
                    cancellationToken);

        if (loan == null)
        {
            return Result<EarlyRepaymentDto>.Failure(
                "Employee loan not found.");
        }

        if (loan.Status != LoanStatus.Active)
        {
            return Result<EarlyRepaymentDto>.Failure(
                "Early repayment is only allowed for active loans.");
        }


        // AD-19: fail closed on incompatible financial data.
        var anomaly = FindLoanFinancialAnomaly(loan);

        if (anomaly != null)
        {
            return Result<EarlyRepaymentDto>.Failure(anomaly);
        }


        // AD-15 bound at creation time (re-checked at approval).
        var bounds = ComputeEarlyRepaymentBounds(loan);

        if (bounds.GBefore < 0)
        {
            return Result<EarlyRepaymentDto>.Failure(
                "Loan financial data is inconsistent; " +
                "early repayment cannot be evaluated.");
        }

        if (dto.Amount > bounds.GBefore)
        {
            return Result<EarlyRepaymentDto>.Failure(
                "Early repayment amount must be greater than zero " +
                $"and at most {bounds.GBefore}.");
        }


        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var request = new EmployeeLoanEarlyRepayment
            {
                EmployeeLoanId = loanId,
                Amount = dto.Amount,
                Status = EarlyRepaymentStatus.Pending,
                ApprovedAt = null,
                ApprovedByUserId = null
            };

            await _context.EmployeeLoanEarlyRepayments
                .AddAsync(request, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Create",
                "EmployeeLoanEarlyRepayment",
                request.Id.ToString(),
                null,
                new
                {
                    request.EmployeeLoanId,
                    request.Amount,
                    Status = "Pending",
                    GBefore = bounds.GBefore
                });

            await transaction.CommitAsync(cancellationToken);

            return Result<EarlyRepaymentDto>.Succeeded(
                _mapper.Map<EarlyRepaymentDto>(request));
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection != null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }


    public async Task<Result<EarlyRepaymentDto>> ApproveEarlyRepaymentAsync(
        int requestId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<EarlyRepaymentDto>.Failure(
                "User ID is required.");
        }


        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            // =====================================================
            // C-05 atomic claim: Pending -> Approved
            // (expected-prior-state predicate; affected-row check;
            //  0 rows => failure. Claim and all money writes live in
            //  the same transaction.)
            // =====================================================

            var now = DateTime.UtcNow;

            var claimed =
                await _context.EmployeeLoanEarlyRepayments
                    .Where(x =>
                        x.Id == requestId &&
                        x.Status == EarlyRepaymentStatus.Pending)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status,
                                EarlyRepaymentStatus.Approved)
                            .SetProperty(x => x.ApprovedAt, now)
                            .SetProperty(x => x.ApprovedByUserId, userId),
                        cancellationToken);

            if (claimed != 1)
            {
                // Rollback restores Pending on failure paths; a second
                // concurrent/duplicate approval observes 0 rows.
                return Result<EarlyRepaymentDto>.Failure(
                    "Early repayment request was already approved " +
                    "or does not exist.");
            }


            var request =
                await _context.EmployeeLoanEarlyRepayments
                    .AsNoTracking()
                    .FirstAsync(
                        x => x.Id == requestId,
                        cancellationToken);


            var loan =
                await _context.EmployeeLoans
                    .Include(x => x.Installments)
                    .FirstOrDefaultAsync(
                        x => x.Id == request.EmployeeLoanId,
                        cancellationToken);

            if (loan == null)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Employee loan not found.");
            }

            if (loan.Status != LoanStatus.Active)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Early repayment is only allowed for active loans.");
            }


            var anomaly = FindLoanFinancialAnomaly(loan);

            if (anomaly != null)
            {
                return Result<EarlyRepaymentDto>.Failure(anomaly);
            }


            // =====================================================
            // Bounds (AD-03/AD-15/AD-25) - re-checked at approval
            // =====================================================

            var e = request.Amount;

            if (e <= 0 || e != decimal.Truncate(e))
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Early repayment amount must be a positive " +
                    "whole number.");
            }

            var bounds = ComputeEarlyRepaymentBounds(loan);

            if (bounds.GBefore < 0)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Loan financial data is inconsistent; " +
                    "early repayment cannot be evaluated.");
            }

            if (e > bounds.GBefore)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Early repayment amount must be greater than zero " +
                    $"and at most {bounds.GBefore}.");
            }


            var rBefore = bounds.RBefore;
            var rAfter = rBefore - e;
            var isFull = rAfter <= 0;

            // AD-09 (definition AD-25): full repayment requires
            // no unresolved Applied rows (Amount - Collected > 0).
            if (isFull && bounds.HasUnresolvedApplied)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Full early repayment is blocked while unresolved " +
                    "applied installments exist.");
            }


            var gAfter = bounds.GBefore - e;

            if (gAfter < 0)
            {
                return Result<EarlyRepaymentDto>.Failure(
                    "Early repayment exceeds the rescheduling balance.");
            }


            // =====================================================
            // Snapshot for audit (C-01: money buckets)
            // =====================================================

            var oldValues = new
            {
                loan.EarlyPaidAmount,
                loan.RemainingAmount,
                loan.Status,
                RBefore = rBefore,
                GBefore = bounds.GBefore
            };


            // =====================================================
            // Money writes - ONLY EarlyPaidAmount/RemainingAmount
            // (C-01: PaidAmount, CollectedAmount, Applied and Paid
            //  rows are never written here)
            // =====================================================

            var eNew = loan.EarlyPaidAmount + e;

            loan.EarlyPaidAmount = eNew;
            loan.RemainingAmount = rAfter > 0 ? rAfter : 0m;


            // =====================================================
            // Schedule handling
            // =====================================================

            var pending =
                loan.Installments
                    .Where(x => x.Status == LoanInstallmentStatus.Pending)
                    .OrderBy(x => x.InstallmentNumber)
                    .ToList();

            var replacementsCreated = 0;
            var neutralizedStatus = (LoanInstallmentStatus?)null;

            if (gAfter > 0)
            {
                // --------------------------------------------
                // Case A: cancel-and-replace (AD-05/AD-06/AD-11)
                // --------------------------------------------

                if (pending.Count == 0)
                {
                    return Result<EarlyRepaymentDto>.Failure(
                        "No pending installments are available for " +
                        "rescheduling.");
                }

                var shares =
                    BuildEarlyRepaymentDistribution(
                        gAfter,
                        pending.Count);

                if (shares == null)
                {
                    return Result<EarlyRepaymentDto>.Failure(
                        "Unable to build a valid rescheduling " +
                        "distribution for this loan.");
                }

                var pendingIds =
                    pending.Select(x => x.Id).ToList();

                // C-05 conditional claim: all Pending originals ->
                // Cancelled, affected-row equality enforced.
                var cancelledCount =
                    await _context.EmployeeLoanInstallments
                        .Where(x =>
                            pendingIds.Contains(x.Id) &&
                            x.Status == LoanInstallmentStatus.Pending)
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(
                                x => x.Status,
                                LoanInstallmentStatus.Cancelled),
                            cancellationToken);

                if (cancelledCount != pendingIds.Count)
                {
                    return Result<EarlyRepaymentDto>.Failure(
                        "Loan schedule changed during early repayment; " +
                        "please retry.");
                }

                // C-06: linked adjustments of the re-cut rows are
                // kept (history preserved); the payroll deduction
                // sweep excludes them through the choke-point
                // filter in ApplyAdjustmentsAsync (status-based).

                // Replacements: first n' originals (earliest in
                // InstallmentNumber order) supply the due dates;
                // remaining originals are cancelled WITHOUT replacement.
                var maxNumber =
                    await _context.EmployeeLoanInstallments
                        .Where(x => x.EmployeeLoanId == loan.Id)
                        .MaxAsync(
                            x => (int?)x.InstallmentNumber,
                            cancellationToken) ?? 0;

                var newInstallments =
                    new List<EmployeeLoanInstallment>();

                for (var i = 0; i < shares.Count; i++)
                {
                    var source = pending[i];

                    newInstallments.Add(
                        new EmployeeLoanInstallment
                        {
                            EmployeeLoanId = loan.Id,
                            InstallmentNumber = maxNumber + i + 1,
                            DueDate = source.DueDate,
                            Amount = shares[i],
                            CollectedAmount = 0m,
                            Status = LoanInstallmentStatus.Pending,
                            PayrollAdjustmentId = null,
                            PaidAt = null,
                            Notes =
                                $"Rescheduled by early repayment " +
                                $"#{requestId}",
                            RescheduledFromInstallmentId = source.Id
                        });
                }

                await _context.EmployeeLoanInstallments
                    .AddRangeAsync(
                        newInstallments,
                        cancellationToken);

                replacementsCreated = newInstallments.Count;
            }
            else
            {
                // --------------------------------------------
                // G_after = 0 neutralization (AD-07 / AD-24)
                // --------------------------------------------

                if (pending.Count > 0)
                {
                    var pendingIds =
                        pending.Select(x => x.Id).ToList();

                    // Full repayment -> PaidEarly (AD-07);
                    // G_after = 0 with R_after > 0 -> Cancelled (AD-24).
                    var targetStatus =
                        isFull
                            ? LoanInstallmentStatus.PaidEarly
                            : LoanInstallmentStatus.Cancelled;

                    var neutralizedCount =
                        await _context.EmployeeLoanInstallments
                            .Where(x =>
                                pendingIds.Contains(x.Id) &&
                                x.Status == LoanInstallmentStatus.Pending)
                            .ExecuteUpdateAsync(
                                setters => setters.SetProperty(
                                    x => x.Status,
                                    targetStatus),
                                cancellationToken);

                    if (neutralizedCount != pendingIds.Count)
                    {
                        return Result<EarlyRepaymentDto>.Failure(
                            "Loan schedule changed during early " +
                            "repayment; please retry.");
                    }

                    neutralizedStatus = targetStatus;
                }

                if (isFull)
                {
                    // AD-16: fully repaid loan -> Completed.
                    loan.Status = LoanStatus.Completed;
                    loan.RemainingAmount = 0m;
                }
            }


            // =====================================================
            // Save
            // =====================================================

            await _context.SaveChangesAsync(cancellationToken);


            // =====================================================
            // Form I assertion (AD-01) - in transaction, fresh read
            // (ExecuteUpdate bypasses the change tracker, so the
            //  assertion must read database truth, not tracked state)
            // =====================================================

            if (loan.Status == LoanStatus.Active ||
                loan.Status == LoanStatus.Completed)
            {
                var rows =
                    await _context.EmployeeLoanInstallments
                        .AsNoTracking()
                        .Where(x => x.EmployeeLoanId == loan.Id)
                        .ToListAsync(cancellationToken);

                var effectiveSum =
                    rows
                        .Where(x =>
                            x.Status == LoanInstallmentStatus.Pending ||
                            x.Status == LoanInstallmentStatus.Applied ||
                            x.Status == LoanInstallmentStatus.Paid)
                        .Sum(x => x.Amount);

                var expected =
                    loan.TotalAmount - loan.EarlyPaidAmount;

                if (effectiveSum != expected)
                {
                    throw new InvalidOperationException(
                        "Form I invariant violated after early " +
                        "repayment: effective schedule total " +
                        $"{effectiveSum} != expected {expected}.");
                }
            }


            // =====================================================
            // Audit (inside the transaction, before commit)
            // =====================================================

            var newValues = new
            {
                RequestId = request.Id,
                Amount = e,
                loan.EarlyPaidAmount,
                loan.RemainingAmount,
                loan.Status,
                RAfter = rAfter,
                GAfter = gAfter,
                ReplacementsCreated = replacementsCreated,
                NeutralizedStatus = neutralizedStatus
            };

            await _auditService.LogAsync(
                "Early Repay",
                "EmployeeLoan",
                loan.Id.ToString(),
                oldValues,
                newValues);


            // =====================================================
            // Commit
            // =====================================================

            await transaction.CommitAsync(cancellationToken);

            return Result<EarlyRepaymentDto>.Succeeded(
                _mapper.Map<EarlyRepaymentDto>(request));
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection != null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }


    public async Task<Result<List<EarlyRepaymentDto>>> GetEarlyRepaymentsAsync(
        int loanId,
        CancellationToken cancellationToken = default)
    {
        var loanExists =
            await _context.EmployeeLoans
                .AsNoTracking()
                .AnyAsync(
                    x => x.Id == loanId,
                    cancellationToken);

        if (!loanExists)
        {
            return Result<List<EarlyRepaymentDto>>.Failure(
                "Employee loan not found.");
        }

        var requests =
            await _context.EmployeeLoanEarlyRepayments
                .AsNoTracking()
                .Where(x => x.EmployeeLoanId == loanId)
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync(cancellationToken);

        return Result<List<EarlyRepaymentDto>>.Succeeded(
            requests
                .Select(x => _mapper.Map<EarlyRepaymentDto>(x))
                .ToList());
    }


    // =========================================================
    // G6 helpers
    // =========================================================

    private sealed record EarlyRepaymentBounds(
        decimal RBefore,
        decimal GBefore,
        bool HasUnresolvedApplied);

    private static EarlyRepaymentBounds ComputeEarlyRepaymentBounds(
        EmployeeLoan loan)
    {
        var t = loan.TotalAmount;
        var p = loan.PaidAmount;
        var eOld = loan.EarlyPaidAmount;

        var rBefore = t - p - eOld;

        if (rBefore < 0)
        {
            rBefore = 0m;
        }

        var appliedUncollected =
            loan.Installments
                .Where(x => x.Status == LoanInstallmentStatus.Applied)
                .Sum(x => x.Amount - x.CollectedAmount);

        var gBefore = rBefore - appliedUncollected;

        var hasUnresolvedApplied =
            loan.Installments
                .Where(x => x.Status == LoanInstallmentStatus.Applied)
                .Any(x => x.Amount - x.CollectedAmount > 0);

        return new EarlyRepaymentBounds(
            rBefore,
            gBefore,
            hasUnresolvedApplied);
    }

    private static string? FindLoanFinancialAnomaly(EmployeeLoan loan)
    {
        foreach (var row in loan.Installments)
        {
            if (row.CollectedAmount < 0)
            {
                return "Loan data anomaly: installment " +
                       $"#{row.InstallmentNumber} has a negative " +
                       "collected amount. Manual reconciliation is " +
                       "required.";
            }

            if (row.CollectedAmount > row.Amount)
            {
                return "Loan data anomaly: installment " +
                       $"#{row.InstallmentNumber} collected more than " +
                       "its amount. Manual reconciliation is required.";
            }

            if (row.Status == LoanInstallmentStatus.Paid &&
                row.CollectedAmount != row.Amount)
            {
                return "Loan data anomaly: paid installment " +
                       $"#{row.InstallmentNumber} does not equal its " +
                       "collected amount. Manual reconciliation is " +
                       "required.";
            }
        }

        return null;
    }

    // AD-04/AD-22/AD-23 distribution. Returns null when no valid
    // schedule exists (caller converts to Failure).
    private static List<decimal>? BuildEarlyRepaymentDistribution(
        decimal g,
        int n)
    {
        if (g <= 0 || n <= 0)
        {
            return null;
        }

        // n' = min(n, ceil(G))
        var ceilG = Math.Ceiling(g);
        var nPrime = (int)Math.Min((decimal)n, ceilG);

        if (nPrime <= 0)
        {
            return null;
        }

        var baseShare = decimal.Floor(g / nPrime);

        var shares = new List<decimal>(nPrime);

        if (baseShare == 0)
        {
            // AD-23 edge: rows before the final receive 1 each;
            // the final carries the positive fractional remainder.
            for (var i = 0; i < nPrime - 1; i++)
            {
                shares.Add(1m);
            }

            shares.Add(g - (nPrime - 1));
        }
        else
        {
            for (var i = 0; i < nPrime - 1; i++)
            {
                shares.Add(baseShare);
            }

            shares.Add(g - (baseShare * (nPrime - 1)));
        }

        // In-transaction assertions: SUM == G exactly, every row > 0,
        // rows before the final whole >= 1, final <= 2 decimal places.
        if (shares.Count != nPrime ||
            shares.Any(x => x <= 0) ||
            shares.Sum() != g)
        {
            return null;
        }

        for (var i = 0; i < shares.Count - 1; i++)
        {
            if (shares[i] < 1 || shares[i] != decimal.Truncate(shares[i]))
            {
                return null;
            }
        }

        var last = shares[^1];

        if (last != decimal.Round(last, 2, MidpointRounding.AwayFromZero))
        {
            return null;
        }

        return shares;
    }

}
