using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Helper;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.AttendanceLogs.Services;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;

public class EmployeeOvertimeService
    : IEmployeeOvertimeService
{
    /// <summary>
    /// Hard cap for a server-side approval snapshot. Exactly the cap is
    /// accepted; one more record is rejected with an instruction to narrow
    /// the filters (never silently truncated).
    /// </summary>
    public const int MaxApprovalSelectionSize = 5000;

    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IAuditService _auditService;
    private readonly IOvertimeCalculationService _overtimeCalculation;
    private readonly IOvertimeApprovalSelectionStore _selectionStore;

    public EmployeeOvertimeService(
        IApplicationDbContext context,
        ICurrentUserService currentUser,
        IAuditService auditService,
        IOvertimeCalculationService overtimeCalculation,
        IOvertimeApprovalSelectionStore selectionStore)
    {
        _context = context;
        _currentUser = currentUser;
        _auditService = auditService;
        _overtimeCalculation = overtimeCalculation;
        _selectionStore = selectionStore;
    }



   public async Task<Result> CreateManualOvertimeAsync(
    CreateManualOvertimeDto dto,
    CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Validate Overtime Type
        // =========================================================

        if (!Enum.IsDefined(dto.Type))
        {
            return Result.Failure(
                "Invalid overtime type.");
        }


        // =========================================================
        // Validate Date/Time
        // =========================================================

        if (dto.StartDateTime >= dto.EndDateTime)
        {
            return Result.Failure(
                "Overtime start time must be before end time.");
        }


        // =========================================================
        // Employee
        // =========================================================

        var employee =
            await _context.Employees
                .AsNoTracking()
                .Include(x => x.WorkSchedule)
                .FirstOrDefaultAsync(
                    x =>
                        x.Id == dto.EmployeeId &&
                        x.IsActive,
                    cancellationToken);

        if (employee == null)
        {
            return Result.Failure(
                "Employee not found or inactive.");
        }


        // =========================================================
        // Work Schedule
        // =========================================================

        var workSchedule =
            employee.WorkSchedule;

        if (workSchedule == null)
        {
            return Result.Failure(
                "Employee does not have a work schedule.");
        }


        // =========================================================
        // Overtime Policy
        // =========================================================

        var overtimePolicy =
            await _context.OvertimePolicies
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.IsDefault,
                    cancellationToken);

        if (overtimePolicy == null)
        {
            return Result.Failure(
                "Default overtime policy was not found.");
        }


        // =========================================================
        // Calculate Total Minutes
        // =========================================================

        var totalMinutes =
            (int)(
                dto.EndDateTime -
                dto.StartDateTime)
            .TotalMinutes;

        if (totalMinutes <= 0)
        {
            return Result.Failure(
                "Overtime duration must be greater than zero.");
        }


        // =========================================================
        // Max Hours Per Day
        // =========================================================

        var maxMinutes =
            overtimePolicy.MaxHoursPerDay * 60;

        if (maxMinutes <= 0)
        {
            return Result.Failure(
                "Maximum overtime hours per day is not configured.");
        }


        if (totalMinutes > maxMinutes)
        {
            return Result.Failure(
                $"Overtime cannot exceed " +
                $"{overtimePolicy.MaxHoursPerDay} " +
                "hours per day.");
        }


        // =========================================================
        // Minimum Normal Overtime Minutes (eligibility threshold)
        // =========================================================

        if (overtimePolicy.MinimumNormalOvertimeMinutes > 0 &&
            totalMinutes < overtimePolicy.MinimumNormalOvertimeMinutes)
        {
            return Result.Failure(
                $"Overtime must be at least " +
                $"{overtimePolicy.MinimumNormalOvertimeMinutes} " +
                "minutes to be eligible.");
        }


        // =========================================================
        // Validate Outside Official Working Hours
        // =========================================================
        //
        // For an overnight overtime period, validate every
        // calendar-day portion against the employee's schedule.
        //

        var currentDate =
            DateOnly.FromDateTime(
                dto.StartDateTime);

        var endDate =
            DateOnly.FromDateTime(
                dto.EndDateTime);

        while (currentDate <= endDate)
        {
            var dayStart =
                currentDate == DateOnly.FromDateTime(
                    dto.StartDateTime)
                    ? dto.StartDateTime
                    : currentDate.ToDateTime(
                        TimeOnly.MinValue);

            var dayEnd =
                currentDate == DateOnly.FromDateTime(
                    dto.EndDateTime)
                    ? dto.EndDateTime
                    : currentDate.AddDays(1)
                        .ToDateTime(
                            TimeOnly.MinValue);

            var startTime =
        TimeOnly.FromDateTime(dayStart);

            var endTime =
                currentDate == endDate
                    ? TimeOnly.FromDateTime(dayEnd)
                    : TimeOnly.MaxValue;

            if (IsOverlappingOfficialShift(
                 dto.StartDateTime,
                 dto.EndDateTime,
                 workSchedule))
            {
                return Result.Failure(
                    "Manual overtime must be outside official working hours.");
            }

            currentDate =
                currentDate.AddDays(1);
        }


        // =========================================================
        // Prevent Duplicate / Overlapping Overtime
        // =========================================================

        var existingOvertimes =
            await _context.EmployeeOvertimes
                .AsNoTracking()
                .Where(
                    x =>
                        x.EmployeeId ==
                            dto.EmployeeId &&

                        x.Status !=
                            OvertimeStatus.Rejected &&

                        x.Status !=
                            OvertimeStatus.Cancelled &&

                        x.StartDateTime <
                            dto.EndDateTime &&

                        x.EndDateTime >
                            dto.StartDateTime)
                .Select(
                    x => x.Id)
                .AnyAsync(
                    cancellationToken);

        if (existingOvertimes)
        {
            return Result.Failure(
                "The overtime period overlaps with an existing overtime record.");
        }


        // =========================================================
        // Basic Salary
        // =========================================================

        var basicSalary =
            await _overtimeCalculation
                .GetBasicSalaryAsync(
                    dto.EmployeeId,
                    cancellationToken);

        if (basicSalary <= 0)
        {
            return Result.Failure(
                "Employee basic salary was not found.");
        }


        // =========================================================
        // Payroll Policy
        // =========================================================

        var payrollPolicy =
            await _context.PayrollPolicys
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.IsDefault,
                    cancellationToken);

        if (payrollPolicy == null)
        {
            return Result.Failure(
                "Default payroll policy was not found.");
        }
        

        var totalWorkingMinutes =
            payrollPolicy.WorkingDays *
            payrollPolicy.WorkingMinutesPerDay;

        if (totalWorkingMinutes <= 0)
        {
            return Result.Failure(
                "Payroll working minutes configuration is invalid.");
        }


        // =========================================================
        // Multiplier
        // =========================================================

        var multiplier =
            _overtimeCalculation
                .GetMultiplier(
                    overtimePolicy,
                    dto.Type);

        if (multiplier <= 0)
        {
            return Result.Failure(
                "Overtime multiplier is invalid.");
        }


        // =========================================================
        // Calculate Hourly Rate + Amount
        // =========================================================

        var calculated =
            _overtimeCalculation
                .CalculateOvertimeAmount(
                    totalMinutes,
                    multiplier,
                    basicSalary,
                    totalWorkingMinutes);


        // =========================================================
        // Create
        // =========================================================

        var overtime =
            new EmployeeOvertime
            {
                EmployeeId =
                    dto.EmployeeId,

                StartDateTime =
                    dto.StartDateTime,

                EndDateTime =
                    dto.EndDateTime,

                TotalMinutes =
                    totalMinutes,

                HourlyRate =
                    calculated.HourlyRate,

                Multiplier =
                    multiplier,

                Amount =
                    calculated.Amount,

                Type =
                    dto.Type,

                Status =
                    OvertimeStatus.Pending,

                Source =
                    OvertimeSource.Manual,

                Reason =
                    dto.Reason,

                IsPaid =
                    false,

                PayrollItemId =
                    null
            };


        await _context.EmployeeOvertimes
            .AddAsync(
                overtime,
                cancellationToken);

        await _context.SaveChangesAsync(
            cancellationToken);


        return Result.Succeeded(
            "Manual overtime created successfully.");
    }


    public async Task<Result> UpdateOvertimeAsync(int id,
    UpdateOvertimeDto dto,
    CancellationToken cancellationToken = default)
    {
        var overtime =
            await _context.EmployeeOvertimes
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

        if (overtime == null)
        {
            return Result.Failure(
                "Overtime record not found.");
        }

        var policy =
         await _context.OvertimePolicies
        .AsNoTracking()
        .FirstOrDefaultAsync(
            x => x.IsDefault,
            cancellationToken);

        if (policy == null)
        {
            return Result.Failure(
                "Default overtime policy not found.");
        }

        var maxMinutesPerDay =
        policy.MaxHoursPerDay * 60;

        // =========================================================
        // Payroll Policy
        // =========================================================

        // لا نسمح بتعديل القيم بعد الاعتماد
        if (overtime.Status != OvertimeStatus.Pending)
        {
            return Result.Failure(
                "Only pending overtime can be modified.");
        }


        // ---------------- Validation ----------------
        if (dto.Type.HasValue)
        {
            if (!Enum.IsDefined(typeof(OvertimeType), dto.Type.Value))
            {
                return Result.Failure(
                    "Invalid overtime type.");
            }
        }
        if (dto.HourlyRate.HasValue &&
            dto.HourlyRate.Value <= 0)
        {
            return Result.Failure(
                "Hourly rate must be greater than zero.");
        }

        if (dto.Multiplier.HasValue &&
            dto.Multiplier.Value <= 0)
        {
            return Result.Failure(
                "Multiplier must be greater than zero.");
        }

        if (dto.Amount.HasValue &&
            dto.Amount.Value < 0)
        {
            return Result.Failure(
                "Amount cannot be negative.");
        }
        if (HasMultipleCalculationChanges(dto))
        {
            return Result.Failure(
                "Only one calculation value can be changed at a time.");
        }
        
        // ---------------- Apply values ----------------

        var newStartDateTime =
            dto.StartDateTime ??
            overtime.StartDateTime;

        var newType =
           dto.Type ?? overtime.Type;

        var newEndDateTime = dto.EndDateTime ??
            overtime.EndDateTime;

        if (newEndDateTime <= newStartDateTime)
        {
            return Result.Failure(
                "End time must be greater than start time.");
        }

var overlap =
        await _context.EmployeeOvertimes
        .AsNoTracking()
        .AnyAsync(
            x =>
            x.Id != id &&
            x.EmployeeId == overtime.EmployeeId &&
            x.StartDateTime < newEndDateTime &&
            x.EndDateTime > newStartDateTime &&
            x.Status != OvertimeStatus.Rejected &&
            x.Status != OvertimeStatus.Cancelled,
            cancellationToken);

        var oldValues = new
        {

            overtime.StartDateTime,
            overtime.EndDateTime,
            overtime.TotalMinutes,
            overtime.Type,
            overtime.Reason,
            overtime.Multiplier,
            overtime.Amount
        };



if (overlap)
        {
            return Result.Failure(
                "Overtime overlaps with another request.");
        }


        // =========================================================
        // Validate Outside Official Working Hours
        // =========================================================
        //
        // For an overnight overtime period, validate every
        // calendar-day portion against the employee's schedule.

        var workSchedule =
            await _context.Employees
                .Where(x => x.Id == overtime.EmployeeId && x.IsActive)
                .Select(x => x.WorkSchedule)
                .FirstOrDefaultAsync(cancellationToken);

        if (workSchedule == null)
        {
            return Result.Failure(
                "Employee work schedule not found.");
        }

        var currentDate =
            DateOnly.FromDateTime(
                newStartDateTime);

        var endDate =
            DateOnly.FromDateTime(
                newEndDateTime);

        while (currentDate <= endDate)
        {
            var dayStart =
                currentDate == DateOnly.FromDateTime(
                    newStartDateTime)
                    ? newStartDateTime
                    : currentDate.ToDateTime(
                        TimeOnly.MinValue);

            var dayEnd =
                currentDate == endDate
                    ? newEndDateTime
                    : currentDate.AddDays(1)
                        .ToDateTime(
                            TimeOnly.MinValue);

            var startTime =
                TimeOnly.FromDateTime(dayStart);

            var endTime =
                currentDate == endDate
                    ? TimeOnly.FromDateTime(dayEnd)
                    : TimeOnly.MaxValue;

            if (IsOverlappingOfficialShift(
                 newStartDateTime,
                 newEndDateTime,
                 workSchedule))
            {
                return Result.Failure(
                    "Overtime must be outside official working hours.");
            }

            currentDate =
                currentDate.AddDays(1);
        }


        var totalMinutes =
       CalculateMinutes(
       newStartDateTime,
       newEndDateTime);

     


        var minutesValidation =
       ValidateOvertimeMinutes(totalMinutes,policy.MaxHoursPerDay);

if (!minutesValidation.Success)
        {
            return minutesValidation;
        }

        // =========================================================
        // Minimum Normal Overtime Minutes (eligibility threshold)
        // =========================================================

        if (policy.MinimumNormalOvertimeMinutes > 0 &&
            totalMinutes < policy.MinimumNormalOvertimeMinutes)
        {
            return Result.Failure(
                $"Overtime must be at least " +
                $"{policy.MinimumNormalOvertimeMinutes} " +
                "minutes to be eligible.");
        }


        var hourlyRate =
            dto.HourlyRate ??
            overtime.HourlyRate;

        var multiplier =
            dto.Multiplier ??
            overtime.Multiplier;

        var amount =
            overtime.Amount;


        // =================================================
        // 1. HourlyRate changed
        //    → calculate Amount
        // =================================================

        if (dto.HourlyRate.HasValue)
        {
            amount =
                OvertimeCalculationHelper.CalculateAmount(
                    totalMinutes,
                    hourlyRate,
                    multiplier);
        }


        // =================================================
        // 2. Multiplier changed
        //    → calculate Amount
        // =================================================

        else if (dto.Multiplier.HasValue)
        {
            amount =
                OvertimeCalculationHelper.CalculateAmount(
                    totalMinutes,
                    hourlyRate,
                    multiplier);
        }

        // =================================================
        // 2. Type changed→ Multiplier changed
        //    → calculate Amount
        // =================================================

        else if (dto.Type.HasValue)
        {
            
                  multiplier =
           _overtimeCalculation
               .GetMultiplier(
                   policy,
                   newType);
       
            amount =
             OvertimeCalculationHelper.CalculateAmount(
                    totalMinutes,
                    hourlyRate,
                    multiplier);
        }


        // =================================================
        // 3. Amount changed
        //    → calculate Multiplier
        //    → HourlyRate remains unchanged
        // =================================================

        else if (dto.Amount.HasValue)
        {
            amount =
                dto.Amount.Value;

            multiplier =
                OvertimeCalculationHelper.CalculateMultiplier(
                    totalMinutes,
                    hourlyRate,
                    amount);

            hourlyRate =
                OvertimeCalculationHelper.CalculateHourlyRate(
                    totalMinutes,
                    multiplier,
                    amount);
        }


        // =================================================
        // 4. TotalMinutes changed
        //    → calculate Amount
        // =================================================

        else if (dto.StartDateTime.HasValue || dto.EndDateTime.HasValue)
        {
            amount =
                OvertimeCalculationHelper.CalculateAmount(
                    totalMinutes,
                    hourlyRate,
                    multiplier);
        }


        // ---------------- Save ----------------
        overtime.StartDateTime = newStartDateTime;
        overtime.EndDateTime = newEndDateTime;
        overtime.TotalMinutes =totalMinutes;
        overtime.Type = newType;
        overtime.HourlyRate =hourlyRate;
        overtime.Multiplier =multiplier;
        overtime.Amount =amount;
        if (dto.Reason != null)
        {
            overtime.Reason =
                dto.Reason;
        }
        var newValues = new
        {
            overtime.StartDateTime,
            overtime.EndDateTime,
            overtime.TotalMinutes,
            overtime.Type,
            overtime.Reason,
            overtime.Multiplier,
            overtime.Amount
        };


        await _auditService.LogAsync(
            "Update",
            "EmployeeOvertime",
            overtime.Id.ToString(),
            oldValues,
            newValues);
        await _context.SaveChangesAsync(
          cancellationToken);

        return Result.Succeeded(
        "Overtime request updated successfully.");
    }

    public async Task<Result> ApproveAsync(int id,
    CancellationToken cancellationToken = default)
    {
        var overtime =
            await _context.EmployeeOvertimes
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (overtime == null)
        {
            return Result.Failure(
                "Overtime request not found.");
        }



        if (overtime.Status != OvertimeStatus.Pending)
        {
            return Result.Failure(
                "Only pending requests can be approved.");
        }

        var oldValues = new
        {
            overtime.Status
        };

        overtime.Status =
            OvertimeStatus.Approved;


        overtime.ApprovedOn =
            DateTime.UtcNow;


        overtime.ApprovedByUserId =
            _currentUser.UserId;

        var newValues = new
        {
            overtime.Status,
            overtime.ApprovedOn,
            overtime.ApprovedByUserId
        };


        await _auditService.LogAsync(
            "Approve",
            "EmployeeOvertime",
            overtime.Id.ToString(),
            oldValues,
            newValues);

        await _context.SaveChangesAsync(
            cancellationToken);



        return Result.Succeeded(
      "Overtime request approved successfully.");
    }

    public async Task<Result<OvertimeApprovalSelectionDto>>
        CreateApprovalSelectionAsync(
            CreateOvertimeApprovalSelectionDto dto,
            CancellationToken cancellationToken = default)
    {
        if (dto == null)
        {
            return Result<OvertimeApprovalSelectionDto>.Failure(
                "Selection filter is required.");
        }

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<OvertimeApprovalSelectionDto>.Failure(
                "User not authenticated.");
        }

        // Apply exactly the same filters as the overtime report, then
        // intersect with Pending. A user status filter can only narrow this
        // set, never widen it to non-pending records.
        var query = OvertimeQueryFilters.Apply(
            _context.EmployeeOvertimes.AsNoTracking(),
            dto.Filter);

        var ids = await query
            .Where(x => x.Status == OvertimeStatus.Pending)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .Take(MaxApprovalSelectionSize + 1)
            .ToListAsync(cancellationToken);

        if (ids.Count > MaxApprovalSelectionSize)
        {
            return Result<OvertimeApprovalSelectionDto>.Failure(
                $"The selection exceeds {MaxApprovalSelectionSize:N0} pending " +
                "overtime requests. Narrow the filters and try again.");
        }

        if (ids.Count == 0)
        {
            return Result<OvertimeApprovalSelectionDto>.Failure(
                "No pending overtime requests match the current filters.");
        }

        var selection = await _selectionStore.CreateAsync(
            userId,
            ids,
            dto.Filter,
            cancellationToken);

        return Result<OvertimeApprovalSelectionDto>.Succeeded(
            new OvertimeApprovalSelectionDto
            {
                Token = selection.Token,
                EligibleCount = selection.EligibleCount,
                ExpiresAtUtc = selection.ExpiresAtUtc,
                Ids = ids
            },
            $"{ids.Count} pending overtime request(s) selected.");
    }

    public async Task<Result> DeleteApprovalSelectionAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Failure("User not authenticated.");
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return Result.Failure("Selection token is required.");
        }

        var deleted = await _selectionStore.DeleteAsync(
            token,
            userId,
            cancellationToken);

        return deleted
            ? Result.Succeeded("Selection discarded.")
            : Result.Failure("Selection not found.");
    }

    public async Task<Result<BulkApproveOvertimeResultDto>> BulkApproveAsync(
        BulkApproveOvertimeDto dto,
        CancellationToken cancellationToken = default)
    {
        if (dto == null)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "Bulk approve data is required.");
        }

        var userId = _currentUser.UserId;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "User not authenticated.");
        }

        var hasIds = dto.Ids is { Count: > 0 };
        var hasToken = !string.IsNullOrWhiteSpace(dto.SelectionToken);

        if (hasIds == hasToken)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "Provide either overtime request IDs or a selection token, not both.");
        }

        return hasToken
            ? await BulkApproveSelectionAsync(dto, userId, cancellationToken)
            : await BulkApproveIdsAsync(dto, userId, cancellationToken);
    }

    private async Task<Result<BulkApproveOvertimeResultDto>>
        BulkApproveIdsAsync(
            BulkApproveOvertimeDto dto,
            string userId,
            CancellationToken cancellationToken)
    {
        var ids = dto.Ids!
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "At least one overtime request is required.");
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        var core = await ApproveResolvedIdsCoreAsync(
            ids,
            userId,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return BuildBulkApproveResult(ids.Count, core);
    }

    private async Task<Result<BulkApproveOvertimeResultDto>>
        BulkApproveSelectionAsync(
            BulkApproveOvertimeDto dto,
            string userId,
            CancellationToken cancellationToken)
    {
        var token = dto.SelectionToken!.Trim();
        var now = DateTime.UtcNow;

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        // Atomic single-use claim. The claim and the approvals commit or
        // roll back together.
        var claimed = await _selectionStore.ClaimAsync(
            token,
            userId,
            now,
            cancellationToken);

        if (!claimed)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "Selection expired or was already used. Create a new selection.");
        }

        var selection = await _selectionStore.GetAsync(
            token,
            userId,
            cancellationToken);

        if (selection == null)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "Selection expired or was already used. Create a new selection.");
        }

        var excludedIds = dto.ExcludedIds is { Count: > 0 }
            ? dto.ExcludedIds.ToHashSet()
            : new HashSet<int>();

        // The persisted snapshot is authoritative. Exclusions can only
        // remove; unknown exclusions are ignored.
        var resolvedIds = selection.EmployeeOvertimeIds
            .Distinct()
            .Where(id => !excludedIds.Contains(id))
            .ToList();

        if (resolvedIds.Count == 0)
        {
            return Result<BulkApproveOvertimeResultDto>.Failure(
                "No overtime requests remain after applying exclusions.");
        }

        var core = await ApproveResolvedIdsCoreAsync(
            resolvedIds,
            userId,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return BuildBulkApproveResult(resolvedIds.Count, core);
    }

    /// <summary>
    /// Shared execution core for both explicit-ID and snapshot modes. The
    /// caller owns the transaction. Status is revalidated at execution time
    /// with a guarded update, then re-read so concurrent changes are
    /// reported as skipped.
    /// </summary>
    private async Task<BulkApproveCoreResult> ApproveResolvedIdsCoreAsync(
        IReadOnlyList<int> ids,
        string userId,
        CancellationToken cancellationToken)
    {
        var approvedItems =
            new List<BulkApproveOvertimeItemResultDto>();

        var skippedItems =
            new List<BulkApproveOvertimeItemResultDto>();

        var rows = await _context.EmployeeOvertimes
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Status,
                EmployeeName = x.Employee.User.FullName
            })
            .ToListAsync(cancellationToken);

        var rowsById =
            rows.ToDictionary(x => x.Id, x => x);

        var pendingIds =
            new List<int>();

        foreach (var id in ids)
        {
            if (!rowsById.TryGetValue(id, out var row))
            {
                skippedItems.Add(
                    new BulkApproveOvertimeItemResultDto
                    {
                        Id = id,
                        EmployeeName = $"Overtime #{id}",
                        Reason = "Overtime request not found."
                    });

                continue;
            }

            if (row.Status != OvertimeStatus.Pending)
            {
                skippedItems.Add(
                    new BulkApproveOvertimeItemResultDto
                    {
                        Id = row.Id,
                        EmployeeName = row.EmployeeName,
                        Reason = "Only pending requests can be approved."
                    });

                continue;
            }

            pendingIds.Add(row.Id);
        }

        if (pendingIds.Count == 0)
        {
            return new BulkApproveCoreResult(
                approvedItems,
                skippedItems);
        }

        var approvedOn =
            DateTime.UtcNow;

        await ApprovePendingRowsAsync(
            pendingIds,
            userId,
            approvedOn,
            cancellationToken);

        var currentRows = await _context.EmployeeOvertimes
            .AsNoTracking()
            .Where(x => pendingIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.ApprovedByUserId
            })
            .ToListAsync(cancellationToken);

        var currentRowsById =
            currentRows.ToDictionary(x => x.Id, x => x);

        var auditEntries =
            new List<AuditLogEntry>();

        foreach (var id in pendingIds)
        {
            var employeeName =
                rowsById[id].EmployeeName;

            if (!currentRowsById.TryGetValue(id, out var current) ||
                current.Status != OvertimeStatus.Approved)
            {
                skippedItems.Add(
                    new BulkApproveOvertimeItemResultDto
                    {
                        Id = id,
                        EmployeeName = employeeName,
                        Reason = "Overtime request was processed by another user."
                    });

                continue;
            }

            approvedItems.Add(
                new BulkApproveOvertimeItemResultDto
                {
                    Id = id,
                    EmployeeName = employeeName,
                    Reason = "Overtime request approved."
                });

            if (current.ApprovedByUserId != userId)
                continue;

            var oldValues = new
            {
                Status = OvertimeStatus.Pending
            };

            var newValues = new
            {
                Status = OvertimeStatus.Approved,
                ApprovedOn = approvedOn,
                ApprovedByUserId = userId
            };

            auditEntries.Add(
                new AuditLogEntry(
                    "Approve",
                    "EmployeeOvertime",
                    id.ToString(),
                    oldValues,
                    newValues));
        }

        if (auditEntries.Count > 0)
        {
            await _auditService.LogBatchAsync(
                auditEntries,
                cancellationToken);
        }

        return new BulkApproveCoreResult(
            approvedItems,
            skippedItems);
    }

    private async Task ApprovePendingRowsAsync(
        IReadOnlyCollection<int> pendingIds,
        string userId,
        DateTime approvedOn,
        CancellationToken cancellationToken)
    {
        if (_context.Database.IsRelational())
        {
            await _context.EmployeeOvertimes
                .Where(x =>
                    pendingIds.Contains(x.Id) &&
                    x.Status == OvertimeStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status,
                            OvertimeStatus.Approved)
                        .SetProperty(x => x.ApprovedOn,
                            approvedOn)
                        .SetProperty(x => x.ApprovedByUserId,
                            userId),
                    cancellationToken);

            return;
        }

        // InMemory test-provider fallback; the relational path above is the
        // production guarded set-based update.
        var rows = await _context.EmployeeOvertimes
            .Where(x =>
                pendingIds.Contains(x.Id) &&
                x.Status == OvertimeStatus.Pending)
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            row.Status = OvertimeStatus.Approved;
            row.ApprovedOn = approvedOn;
            row.ApprovedByUserId = userId;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    private static Result<BulkApproveOvertimeResultDto>
        BuildBulkApproveResult(
            int totalRequested,
            BulkApproveCoreResult core)
    {
        var resultDto =
            new BulkApproveOvertimeResultDto
            {
                TotalRequested = totalRequested,
                ApprovedCount = core.Approved.Count,
                SkippedCount = core.Skipped.Count,
                Approved = core.Approved,
                Skipped = core.Skipped
            };

        return Result<BulkApproveOvertimeResultDto>.Succeeded(
            resultDto,
            $"{core.Approved.Count} overtime request(s) approved, {core.Skipped.Count} skipped.");
    }

    private sealed record BulkApproveCoreResult(
        List<BulkApproveOvertimeItemResultDto> Approved,
        List<BulkApproveOvertimeItemResultDto> Skipped);

    public async Task<Result> RejectAsync(int id,
    string rejectionReason,
    CancellationToken cancellationToken = default)
    {
        var overtime =
            await _context.EmployeeOvertimes
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (overtime == null)
        {
            return Result.Failure(
                "Overtime request not found.");
        }



        if (overtime.Status != OvertimeStatus.Pending)
        {
            return Result.Failure(
                "Only pending requests can be rejected.");
        }

        var oldValues = new
        {
            overtime.Status
        };

        overtime.Status =
            OvertimeStatus.Rejected;


        overtime.RejectedOn =
            DateTime.UtcNow;


        overtime.RejectedByUserId =
            _currentUser.UserId;


        overtime.RejectionReason =
            rejectionReason;

        var newValues = new
        {
            overtime.Status,
            overtime.RejectionReason,
            overtime.RejectedOn,
            overtime.RejectedByUserId
        };


        await _auditService.LogAsync(
            "Reject",
            "EmployeeOvertime",
            overtime.Id.ToString(),
            oldValues,
            newValues);

        await _context.SaveChangesAsync(
            cancellationToken);



        return Result.Succeeded(
       "Overtime request rejected successfully.");
    }

    public async Task<Result> CancelAsync(
     int id,
     CancelEmployeeOvertimeDto dto,
     CancellationToken cancellationToken = default)
    {
        var overtime =
            await _context.EmployeeOvertimes
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);


        if (overtime == null)
        {
            return Result.Failure(
                "Overtime request not found.");
        }


        if (overtime.Status != OvertimeStatus.Pending)
        {
            return Result.Failure(
                "Only pending overtime can be cancelled.");
        }
        var oldValues = new
        {
            overtime.Status
        };

        overtime.Status = OvertimeStatus.Cancelled;

        overtime.CancellationReason =
            dto.Reason;


        overtime.CancelledOn =
            DateTime.UtcNow;


        overtime.CancelledByUserId =
            _currentUser.UserId;
        var newValues = new
        {
            overtime.Status,
            overtime.CancellationReason,
            overtime.CancelledOn,
            overtime.CancelledByUserId
        };


        await _auditService.LogAsync(
            "Cancel",
            "EmployeeOvertime",
            overtime.Id.ToString(),
            oldValues,
            newValues);

        await _context.SaveChangesAsync(
            cancellationToken);


        return Result.Succeeded(
            "Overtime request cancelled successfully.");
    }

    public async Task<Result> DeleteAsync(int id,
    CancellationToken cancellationToken = default)
    {
        var overtime =
            await _context.EmployeeOvertimes
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);



        if (overtime == null)
        {
            return Result.Failure(
                "Overtime request not found.");
        }



        if (overtime.Status != OvertimeStatus.Pending)
        {
            return Result.Failure(
                "Only pending overtime can be deleted.");
        }

        if (overtime.IsPaid)
        {
            return Result.Failure(
                "Paid overtime cannot be deleted.");
        }

        var oldValues = new
        {
            overtime.EmployeeId,
            overtime.StartDateTime,                                    
            overtime.TotalMinutes,
            overtime.Amount,
            overtime.Status,
            overtime.IsPaid
        };

        overtime.IsDeleted = true;

        overtime.IsActive = false;

        var newValues = new
        {
            overtime.IsDeleted,
            overtime.IsActive
        };


        await _auditService.LogAsync(
            "Delete",
            "EmployeeOvertime",
            overtime.Id.ToString(),
            oldValues,
            newValues);

        await _context.SaveChangesAsync(
            cancellationToken);



        return Result.Succeeded(
     "Overtime request deleted successfully.");
    }


    //===================== Helpers ===========

    private static int CalculateMinutes(
    DateTime startDateTime,
    DateTime endDateTime)
    {
        if (endDateTime <= startDateTime)
            return 0;

        return (int)(endDateTime - startDateTime).TotalMinutes;
    }

    private static bool HasMultipleCalculationChanges(
    UpdateOvertimeDto dto)
    {
        var count = 0;

        if (dto.StartDateTime.HasValue|| dto.EndDateTime.HasValue||dto.Type.HasValue)
            count++;

        if (dto.HourlyRate.HasValue)
            count++;

        if (dto.Multiplier.HasValue)
            count++;

        if (dto.Amount.HasValue)
            count++;

        return count > 1;
    }

    private static Result ValidateOvertimeMinutes(
    int totalMinutes,
    decimal maxHoursPerDay)
    {
        if (totalMinutes <= 0)
        {
            return Result.Failure(
                "Total minutes must be greater than zero.");
        }

        var maxMinutes =
            maxHoursPerDay * 60;

        if (totalMinutes > maxMinutes)
        {
            return Result.Failure(
                $"Total overtime cannot exceed " +
                $"{maxHoursPerDay} hours per day.");
        }

        return Result.Succeeded();
    }

    private static bool IsOverlappingOfficialShift(
      DateTime startDateTime,
      DateTime endDateTime,
      WorkSchedule schedule)
    {
        if (startDateTime >= endDateTime)
        {
            return false;
        }

        var currentDate =
            DateOnly.FromDateTime(startDateTime);

        var endDate =
            DateOnly.FromDateTime(endDateTime);

        while (currentDate <= endDate)
        {
            // =====================================================
            // First Shift
            // =====================================================

            var firstShiftStart =
                currentDate.ToDateTime(
                    schedule.FirstShiftStart);

            var firstShiftEnd =
                CreateShiftEndDateTime(
                    currentDate,
                    schedule.FirstShiftStart,
                    schedule.FirstShiftEnd);

            if (IsOverlapping(
                    startDateTime,
                    endDateTime,
                    firstShiftStart,
                    firstShiftEnd))
            {
                return true;
            }


            // =====================================================
            // Second Shift
            // =====================================================

            if (schedule.SecondShiftStart.HasValue &&
                schedule.SecondShiftEnd.HasValue)
            {
                var secondShiftStart =
                    currentDate.ToDateTime(
                        schedule.SecondShiftStart.Value);

                var secondShiftEnd =
                    CreateShiftEndDateTime(
                        currentDate,
                        schedule.SecondShiftStart.Value,
                        schedule.SecondShiftEnd.Value);

                if (IsOverlapping(
                        startDateTime,
                        endDateTime,
                        secondShiftStart,
                        secondShiftEnd))
                {
                    return true;
                }
            }

            currentDate =
                currentDate.AddDays(1);
        }

        return false;
    }

    private static DateTime CreateShiftEndDateTime(
    DateOnly date,
    TimeOnly shiftStart,
    TimeOnly shiftEnd)
    {
        var start =
            date.ToDateTime(shiftStart);

        var end =
            date.ToDateTime(shiftEnd);

        // الشفت يعبر منتصف الليل
        if (shiftEnd <= shiftStart)
        {
            end = end.AddDays(1);
        }

        return end;
    }

    private static bool IsOverlapping(
     DateTime start,
     DateTime end,
     DateTime shiftStart,
     DateTime shiftEnd)
    {
        return start < shiftEnd &&
               end > shiftStart;
    }

}