using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Services;

public class LeavePolicyRecalculationService : ILeavePolicyRecalculationService
{
    private readonly IApplicationDbContext _context;
    private readonly IValidator<RecalculationApplyDto> _applyValidator;
    private readonly IAuditService _auditService;
    private readonly ICurrentUserService _currentUser;
    private readonly IServiceScopeFactory _scopeFactory;


    public LeavePolicyRecalculationService(
        IApplicationDbContext context,
        IValidator<RecalculationApplyDto> applyValidator,
        IAuditService auditService,
        ICurrentUserService currentUser,
        IServiceScopeFactory scopeFactory)
    {
        _context = context;
        _applyValidator = applyValidator;
        _auditService = auditService;
        _currentUser = currentUser;
        _scopeFactory = scopeFactory;
    }



    public async Task<Result<RecalculationPreviewDto>> PreviewAsync(
        int policyId,
        CancellationToken cancellationToken = default)
    {
        var policy = await _context.LeavePolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == policyId,
                cancellationToken);


        if (policy == null)
            return Result<RecalculationPreviewDto>.Failure(
                "Leave policy not found.");


        var year = DateTime.UtcNow.Year;


        // =========================================================
        // OD-5: only RequiresBalance types are recalculated;
        // inactive policies are not recalculated (no auto trigger
        // on IsActive false->true either - recalc stays explicit).
        // =========================================================

        if (!policy.RequiresBalance)
        {
            return Result<RecalculationPreviewDto>.Succeeded(
                BuildNotApplicablePreview(
                    policy,
                    year,
                    "This leave type does not use balances. There is nothing to recalculate."),
                "This leave type does not use balances.");
        }


        if (!policy.IsActive)
        {
            return Result<RecalculationPreviewDto>.Succeeded(
                BuildNotApplicablePreview(
                    policy,
                    year,
                    "The leave policy is inactive. Recalculation is not applied to inactive policies."),
                "The leave policy is inactive.");
        }


        var yearUtc = DateTime.UtcNow;


        var balances = await _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Include(x => x.Employee)
            .ThenInclude(x => x.User)
            .Where(x =>
                x.Year == year &&
                x.LeaveType == policy.LeaveType)
            .OrderBy(x => x.EmployeeId)
            .ToListAsync(cancellationToken);


        var employeeIdsWithBalance =
            balances.Select(x => x.EmployeeId).ToHashSet();


        // =========================================================
        // OD-8: employees eligible for a balance row but without
        // one are REPORT ONLY - never created here (generation is
        // a Window 3 responsibility). Eligibility mirrors the
        // generator's active-employee path (read-only).
        // =========================================================

        var employeesWithoutRow = await _context.Employees
            .AsNoTracking()
            .Include(x => x.User)
            .Where(x =>
                x.IsActive &&
                x.HireDate.Year <= year &&
                !employeeIdsWithBalance.Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);


        var rows = new List<RecalculationImpactRowDto>();

        var changedCount = 0;


        foreach (var balance in balances)
        {
            var newEntitlement = ComputeNewEntitlement(
                balance.Employee.HireDate,
                policy,
                year);


            // =========================================================
            // OD-4 (mapping A): TotalDays = max(New, UsedDays);
            // RemainingDays = TotalDays - UsedDays
            // (formula value); UsedDays is never written (OD-6).
            // =========================================================

            var newTotal = Math.Max(
                newEntitlement,
                balance.UsedDays);


            var changeType =
                newTotal > balance.TotalDays
                    ? "Increase"
                    : newTotal < balance.TotalDays
                        ? "Decrease"
                        : "Unchanged";


            if (changeType != "Unchanged")
                changedCount++;


            rows.Add(new RecalculationImpactRowDto
            {
                EmployeeId = balance.EmployeeId,

                EmployeeName = balance.Employee.User.FullName,

                Year = year,

                HasBalanceRow = true,

                CurrentTotalDays = balance.TotalDays,

                UsedDays = balance.UsedDays,

                CurrentRemainingDays = balance.RemainingDays,

                NewEntitlement = newEntitlement,

                NewTotalDays = newTotal,

                NewRemainingDays = newTotal - balance.UsedDays,

                ChangeType = changeType
            });
        }


        foreach (var employee in employeesWithoutRow)
        {
            var wouldBeEntitlement = ComputeNewEntitlement(
                employee.HireDate,
                policy,
                year);


            rows.Add(new RecalculationImpactRowDto
            {
                EmployeeId = employee.Id,

                EmployeeName = employee.User.FullName,

                Year = year,

                HasBalanceRow = false,

                CurrentTotalDays = null,

                UsedDays = null,

                CurrentRemainingDays = null,

                NewEntitlement = wouldBeEntitlement,

                NewTotalDays = null,

                NewRemainingDays = null,

                ChangeType = "MissingBalanceRow"
            });
        }


        var affectedRowCount = balances.Count;


        var preview = new RecalculationPreviewDto
        {
            PolicyId = policy.Id,

            LeaveTypeId = (int)policy.LeaveType,

            LeaveType = policy.LeaveType.ToString(),

            LeaveTypeName = policy.LeaveType.ToString(),

            Year = year,

            IsRecalculationApplicable = true,

            Message =
                affectedRowCount == 0
                    ? "No existing balance rows were found for the current year."
                    : "Review the impact and confirm to apply.",

            PreviewToken = ComputePreviewToken(
                policy,
                balances,
                year),

            GeneratedOn = yearUtc,

            HasChanges = changedCount > 0,

            EmployeeCount =
                affectedRowCount + employeesWithoutRow.Count,

            AffectedRowCount = affectedRowCount,

            ChangedRowCount = changedCount,

            UnchangedRowCount = affectedRowCount - changedCount,

            MissingRowReportCount = employeesWithoutRow.Count,

            SkippedRowCount = affectedRowCount - changedCount,

            Rows = rows
        };


        // Existing codebase confirmation pattern (see
        // DepartmentService ConfirmationRequired usage): the preview
        // is the first call; apply is the confirmed second call.

        return affectedRowCount > 0
            ? Result<RecalculationPreviewDto>.ConfirmationRequired(
                preview,
                preview.Message)
            : Result<RecalculationPreviewDto>.Succeeded(
                preview,
                preview.Message);
    }



    public async Task<Result<RecalculationApplyResultDto>> ApplyAsync(
        int policyId,
        RecalculationApplyDto dto,
        CancellationToken cancellationToken = default)
    {
        var validation = await _applyValidator.ValidateAsync(
            dto,
            cancellationToken);


        if (!validation.IsValid)
        {
            return Result<RecalculationApplyResultDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    validation.Errors.Select(x => x.ErrorMessage)));
        }


        var policy = await _context.LeavePolicies
            .FirstOrDefaultAsync(
                x => x.Id == policyId,
                cancellationToken);


        if (policy == null)
            return Result<RecalculationApplyResultDto>.Failure(
                "Leave policy not found.");


        var year = DateTime.UtcNow.Year;


        // RC-9 / OD-5: non-balance leave types have nothing to
        // recalculate - explicit no-op success, zero balance writes.

        if (!policy.RequiresBalance)
        {
            return Result<RecalculationApplyResultDto>.Succeeded(
                new RecalculationApplyResultDto
                {
                    PolicyId = policy.Id,

                    LeaveTypeId = (int)policy.LeaveType,

                    LeaveType = policy.LeaveType.ToString(),

                    Year = year,

                    ReferenceDate = DateTime.UtcNow,

                    EmployeeCount = 0,

                    ProcessedRowCount = 0,

                    ChangedRowCount = 0,

                    SkippedRowCount = 0,

                    MissingRowReportCount = 0,

                    Result = "NoOp"
                },
                "This leave type does not use balances. Nothing was recalculated.");
        }


        // OD-5: an inactive policy must not be recalculated.

        if (!policy.IsActive)
        {
            return Result<RecalculationApplyResultDto>.Failure(
                "The leave policy is inactive. Recalculation is not applied to inactive policies.");
        }


        var balances = await _context.EmployeeLeaveBalances
            .Include(x => x.Employee)
            .Where(x =>
                x.Year == year &&
                x.LeaveType == policy.LeaveType)
            .OrderBy(x => x.EmployeeId)
            .ToListAsync(cancellationToken);


        var employeeIdsWithBalance =
            balances.Select(x => x.EmployeeId).ToHashSet();


        var missingRowCount = await _context.Employees
            .CountAsync(
                x =>
                    x.IsActive &&
                    x.HireDate.Year <= year &&
                    !employeeIdsWithBalance.Contains(x.Id),
                cancellationToken);


        // =========================================================
        // OD-15: Apply must be bound to the exact preview the HR
        // user reviewed. The preview token is a server-computed
        // fingerprint of the policy row + the in-scope balance
        // rows; it is recomputed from freshly read data inside the
        // apply flow and any mismatch rejects the apply and
        // requires a fresh Preview. Never silently apply a result
        // different from the approved preview.
        // =========================================================

        var currentToken = ComputePreviewToken(
            policy,
            balances,
            year);


        if (!string.Equals(
                currentToken,
                dto.PreviewToken,
                StringComparison.Ordinal))
        {
            return Result<RecalculationApplyResultDto>.Failure(
                "The preview is stale or the policy/balance data has changed since it was generated. Please request a fresh Preview.");
        }


        // =========================================================
        // OD-1: the recalculation reference date is the actual
        // Apply execution timestamp (not HR-selected).
        // =========================================================

        var referenceDate = DateTime.UtcNow;


        var processedCount = balances.Count;

        var changedCount = 0;


        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;


        try
        {
            // =========================================================
            // OD-14: one all-or-nothing transaction covering every
            // targeted balance update; any failure rolls back the
            // entire operation - no partially committed recalculation.
            // =========================================================

            transaction = await _context.Database
                .BeginTransactionAsync(cancellationToken);


            foreach (var balance in balances)
            {
                var newEntitlement = ComputeNewEntitlement(
                    balance.Employee.HireDate,
                    policy,
                    year);


                // OD-4 mapping A: TotalDays = max(New, UsedDays).
                var newTotal = Math.Max(
                    newEntitlement,
                    balance.UsedDays);


                if (newTotal != balance.TotalDays)
                {
                    // Only the entitlement column is written;
                    // UsedDays is preserved byte-identical (OD-6).

                    balance.TotalDays = newTotal;

                    balance.ModifiedOn = referenceDate;

                    balance.ModifiedBy = _currentUser.UserId;

                    changedCount++;
                }
            }


            await _context.SaveChangesAsync(cancellationToken);


            // =========================================================
            // OD-12: exactly ONE Summary Audit event per recalculation
            // operation (no per-row events, no separate durable
            // approval record). The explicit-apply confirmation is
            // carried in this event. Written inside the transaction
            // so it commits atomically with the balance updates.
            // =========================================================

            await _auditService.LogAsync(
                AuditActions.Recalculate,
                nameof(LeavePolicy),
                policy.Id.ToString(),
                null,
                new
                {
                    LeaveType = policy.LeaveType.ToString(),

                    Year = year,

                    EmployeeCount =
                        processedCount + missingRowCount,

                    ProcessedRowCount = processedCount,

                    SkippedRowCount = processedCount - changedCount,

                    ExecutedOn = referenceDate,

                    Result = "Success",

                    ConfirmedApply = true,

                    ConfirmedByUserId = _currentUser.UserId,

                    PolicyId = policy.Id,

                    ChangedRowCount = changedCount,

                    MissingRowReportCount = missingRowCount
                },
                cancellationToken);


            await transaction.CommitAsync(cancellationToken);


            return Result<RecalculationApplyResultDto>.Succeeded(
                new RecalculationApplyResultDto
                {
                    PolicyId = policy.Id,

                    LeaveTypeId = (int)policy.LeaveType,

                    LeaveType = policy.LeaveType.ToString(),

                    Year = year,

                    ReferenceDate = referenceDate,

                    EmployeeCount =
                        processedCount + missingRowCount,

                    ProcessedRowCount = processedCount,

                    ChangedRowCount = changedCount,

                    SkippedRowCount = processedCount - changedCount,

                    MissingRowReportCount = missingRowCount,

                    Result = "Success"
                },
                "Recalculation applied successfully.");
        }
        catch (Exception)
        {
            // OD-14: roll back the entire operation on any failure.

            if (transaction != null)
                await transaction.RollbackAsync(CancellationToken.None);


            // OD-12: the Summary Audit event records the Result of
            // the operation, so a failed apply is recorded as one
            // failure event (still one event, never per-row). It is
            // written after rollback on a fresh scope so no partial
            // balance change can be persisted with it.

            await TryLogFailureAsync(
                policy,
                year,
                processedCount,
                changedCount,
                missingRowCount,
                referenceDate);


            return Result<RecalculationApplyResultDto>.Failure(
                "Recalculation failed and was fully rolled back. No balance was changed. Please request a fresh Preview and try again.");
        }
    }



    // =========================================================
    // Entitlement semantics - OD-2: the EXISTING month-based
    // proration approach exactly as established by
    // LeaveBalanceGeneratorService (hire-month granularity,
    // Math.Round AwayFromZero for Annual/Sick, Math.Min clamp).
    // No U3 distribution/cutoff/rounding may be invented here.
    // =========================================================

    private static int ComputeNewEntitlement(
        DateTime hireDate,
        LeavePolicy policy,
        int year)
    {
        int totalDays;


        if (hireDate.Year < year)
        {
            totalDays = policy.MaximumDaysPerYear;
        }
        else
        {
            var remainingMonths =
                12 - hireDate.Month + 1;


            if (policy.LeaveType == LeaveType.Annual ||
                policy.LeaveType == LeaveType.Sick)
            {
                totalDays = (int)Math.Round(
                    remainingMonths * policy.DaysPerMonth,
                    MidpointRounding.AwayFromZero);
            }
            else
            {
                totalDays = policy.MaximumDaysPerYear;
            }
        }


        return Math.Min(
            totalDays,
            policy.MaximumDaysPerYear);
    }



    // =========================================================
    // OD-15 preview precondition: a deterministic SHA-256
    // fingerprint over the policy row and every in-scope balance
    // row. Rebuilt from freshly read data at Apply; any change to
    // the policy or the relevant balance data changes the token
    // and rejects the Apply (fresh Preview required).
    // =========================================================

    private static string ComputePreviewToken(
        LeavePolicy policy,
        IReadOnlyList<Domin.Entities.EmployeeLeaves.EmployeeLeaveBalance> balances,
        int year)
    {
        var canonical = new StringBuilder();

        canonical.Append(policy.Id).Append('|');
        canonical.Append(policy.LeaveType).Append('|');
        canonical.Append(policy.DaysPerMonth.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('|');
        canonical.Append(policy.MaximumDaysPerYear).Append('|');
        canonical.Append(policy.AllowNegativeBalance).Append('|');
        canonical.Append(policy.MaxNegativeDays).Append('|');
        canonical.Append(policy.MaximumDaysPerRequest).Append('|');
        canonical.Append(policy.RequiresBalance).Append('|');
        canonical.Append(policy.IsActive).Append('|');
        canonical.Append(policy.ModifiedOn?.Ticks ?? 0).Append('|');
        canonical.Append(year).Append('|');


        foreach (var balance in balances.OrderBy(x => x.EmployeeId))
        {
            canonical.Append(balance.EmployeeId).Append(':');
            canonical.Append(balance.TotalDays).Append(':');
            canonical.Append(balance.UsedDays).Append(':');
            canonical.Append(balance.ModifiedOn?.Ticks ?? 0).Append(';');
        }


        var bytes = Encoding.UTF8.GetBytes(canonical.ToString());

        var hash = SHA256.HashData(bytes);

        return Convert.ToHexString(hash);
    }



    private static RecalculationPreviewDto BuildNotApplicablePreview(
        LeavePolicy policy,
        int year,
        string message)
    {
        return new RecalculationPreviewDto
        {
            PolicyId = policy.Id,

            LeaveTypeId = (int)policy.LeaveType,

            LeaveType = policy.LeaveType.ToString(),

            LeaveTypeName = policy.LeaveType.ToString(),

            Year = year,

            IsRecalculationApplicable = false,

            Message = message,

            PreviewToken = string.Empty,

            GeneratedOn = DateTime.UtcNow,

            HasChanges = false,

            EmployeeCount = 0,

            AffectedRowCount = 0,

            ChangedRowCount = 0,

            UnchangedRowCount = 0,

            MissingRowReportCount = 0,

            SkippedRowCount = 0,

            Rows = []
        };
    }



    private async Task TryLogFailureAsync(
        LeavePolicy policy,
        int year,
        int processedCount,
        int changedCount,
        int missingRowCount,
        DateTime referenceDate)
    {
        try
        {
            // The ambient scoped DbContext may still track entities
            // from the rolled-back transaction; the failure audit is
            // written on a fresh scope so it can never persist a
            // partial recalculation alongside itself.

            using var scope = _scopeFactory.CreateScope();

            var auditService =
                scope.ServiceProvider.GetRequiredService<IAuditService>();

            await auditService.LogAsync(
                AuditActions.Recalculate,
                nameof(LeavePolicy),
                policy.Id.ToString(),
                null,
                new
                {
                    LeaveType = policy.LeaveType.ToString(),

                    Year = year,

                    EmployeeCount =
                        processedCount + missingRowCount,

                    ProcessedRowCount = processedCount,

                    SkippedRowCount = processedCount - changedCount,

                    ExecutedOn = referenceDate,

                    Result = "Failure",

                    ConfirmedApply = true,

                    ConfirmedByUserId = _currentUser.UserId,

                    PolicyId = policy.Id,

                    ChangedRowCount = changedCount,

                    MissingRowReportCount = missingRowCount
                });
        }
        catch
        {
            // Audit must never mask the rollback outcome.
        }
    }
}
