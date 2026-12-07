using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;

public class EmployeeSpecialLeaveService : IEmployeeSpecialLeaveService
{
    private readonly IApplicationDbContext _context;
    private readonly IEmployeeSpecialLeaveQueries _queries;
    private readonly IFileStorageService _fileStorage;
    private readonly INotificationService _notificationService;
    private readonly IEmployeeSpecialLeaveOperationSnapshotStore _snapshotStore;
    private readonly IEmployeeSpecialLeaveOperationGate _gate;
    private readonly ILogger<EmployeeSpecialLeaveService> _logger;
    private readonly IAuditService _auditService;

    public EmployeeSpecialLeaveService(
        IApplicationDbContext context,
        IEmployeeSpecialLeaveQueries queries,
        IFileStorageService fileStorage,
        INotificationService notificationService,
        IEmployeeSpecialLeaveOperationSnapshotStore snapshotStore,
        IEmployeeSpecialLeaveOperationGate gate,
        ILogger<EmployeeSpecialLeaveService> logger,
        IAuditService auditService)
    {
        _context = context;
        _queries = queries;
        _fileStorage = fileStorage;
        _notificationService = notificationService;
        _snapshotStore = snapshotStore;
        _gate = gate;
        _logger = logger;
        _auditService = auditService;
    }



    public async Task<Result<SpecialLeaveDto>> CreateAsync(
       int employeeId,
       string userId,
       CreateSpecialLeaveDto dto,
       CancellationToken cancellationToken = default,
       string? idempotencyKey = null)
    {
        // Pure input validation — no database access, no lock (Q6 design §3.1).
        if (!Enum.IsDefined(typeof(SpecialLeaveType), dto.Type))
        {
            return Result<SpecialLeaveDto>.Failure(
                "Invalid special leave type.");
        }

        // Q6: employee-level gate serializes conflicting operations for the
        // same employee; a bounded wait that times out becomes a Failure.
        var gateLease = await _gate.TryEnterAsync(
            employeeId,
            cancellationToken);

        if (gateLease == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Another special leave operation for this employee is in progress. Please retry.");
        }

        try
        {
            // Q7 Option B: idempotency check under the gate, before any write.
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var replay = await TryReplayIdempotentCreateAsync(
                    employeeId,
                    idempotencyKey,
                    cancellationToken);

                if (replay != null)
                {
                    return replay;
                }
            }

            // Q5: the leave row, the balance changes and the snapshot rows
            // commit together or not at all.
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken);

            EmployeeSpecialLeave leave;

            try
            {
                var employeeExists =
                    await _context.Employees
                    .AnyAsync(
                        x => x.Id == employeeId,
                        cancellationToken);


                if (!employeeExists)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Employee not found");
                }

                // D4 (Window 4): reject any StartDate in the past — Q9 UTC
                // date-only clock, the same convention UpdateAsync already
                // enforces. Today itself is allowed (a leave granted today
                // for today is valid; it becomes uneditable immediately
                // under Q11's inclusive started-guard). Placed INSIDE the
                // transaction, after the idempotency replay above, so a
                // duplicate submission still replays its original result
                // (Q7 Option B) instead of being rejected on a now-past
                // date.
                var today = DateOnly.FromDateTime(DateTime.UtcNow);

                if (dto.StartDate < today)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "The start date cannot be in the past.");
                }



                var policy =
                    await _context.LeavePolicies
                    .FirstOrDefaultAsync(
                        x => x.LeaveType == (LeaveType)dto.Type,
                        cancellationToken);



                if (policy == null)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Leave policy not found");
                }




                // Q8 (Agent 4): MaximumDaysPerRequest <= 0 means NO Special
                // Leave request may be created for this type (NOT unlimited).
                // Backend validation is authoritative; fail closed.
                if (policy.MaximumDaysPerRequest <= 0)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave requests are not allowed by the leave policy for this type.");
                }



                // ===============================
                // Marriage can be granted once
                // ===============================

                if (dto.Type == SpecialLeaveType.Marriage)
                {
                    var marriageExists =
                        await _context.EmployeeSpecialLeaves
                        .AnyAsync(
                            x =>
                            x.EmployeeId == employeeId &&
                            x.Type == SpecialLeaveType.Marriage &&
                            x.Status != SpecialLeaveStatus.Cancelled,
                            cancellationToken);


                    if (marriageExists)
                    {
                        return Result<SpecialLeaveDto>.Failure(
                            "Marriage leave can only be granted once during employment.");
                    }
                }




                // ===============================
                // Calculate period
                // ===============================

                var startDate = dto.StartDate;

                DateOnly endDate;
                int totalDays;


                if (dto.Type == SpecialLeaveType.Marriage)
                {
                    // Q8/D4: duration derives from the PER-REQUEST cap.
                    (endDate, totalDays) =
                        CalculateMarriageLeavePeriod(
                            startDate,
                            policy.MaximumDaysPerRequest);
                }
                else
                {
                    // Q8/D4: duration derives from the PER-REQUEST cap.
                    (endDate, totalDays) =
                        CalculateBereavementLeavePeriod(
                            startDate,
                            policy.MaximumDaysPerRequest);
                }
                if (await HasOverlappingSpecialLeaveAsync(
                       employeeId,
                       startDate,
                       endDate,
                       null,
                       cancellationToken))
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Employee already has another special leave during this period.");
                }


                // ===============================
                // Create leave
                // ===============================

                leave = new EmployeeSpecialLeave
                {
                    EmployeeId = employeeId,

                    Type = dto.Type,

                    StartDate = startDate,

                    EndDate = endDate,

                    TotalDays = totalDays,

                    Reason = dto.Reason,


                    // حسب تصميمك الحالي
                    Status = SpecialLeaveStatus.Approved,


                    ApprovedByUserId = userId,

                    ApprovedOn = DateTime.UtcNow
                };



                _context.EmployeeSpecialLeaves.Add(leave);



                await _context.SaveChangesAsync(
                    cancellationToken);

                var operationSnapshot =
                    await BuildAndApplyOperationSnapshotAsync(
                        leave,
                        userId,
                        cancellationToken);

                // Q7: persist the idempotency key with the operation result
                // so a duplicate submission can replay it (Agent 1's hook).
                operationSnapshot.OperationCorrelationReference =
                    idempotencyKey;

                await _snapshotStore.RecordApplyAsync(
                    operationSnapshot,
                    cancellationToken);

                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                return Result<SpecialLeaveDto>.Failure(
                    "The leave balance was modified by another operation. Please retry.");
            }
            catch
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                throw;
            }

            await transaction.CommitAsync(cancellationToken);

            // Q5 (Agent 4): audit runs strictly AFTER commit, outside the
            // transaction — an audit failure is recorded independently and
            // must never roll back the committed operation.
            try
            {
                await _auditService.LogAsync(
                    AuditActions.Create,
                    nameof(EmployeeSpecialLeave),
                    leave.Id.ToString(),
                    null,
                    new
                    {
                        leave.EmployeeId,
                        leave.Type,
                        leave.StartDate,
                        leave.EndDate,
                        leave.TotalDays,
                        leave.Reason,
                        leave.Status
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Special leave audit logging failed after commit for entity {EntityId}.",
                    leave.Id);
            }

            // Q5: notification runs strictly AFTER commit inside try/catch —
            // it can never roll back or fail the committed operation.
            try
            {
                var employee = await _context.Employees
                    .Include(x => x.User)
                    .FirstOrDefaultAsync(x => x.Id == employeeId, cancellationToken);

                if (employee is not null)
                {
                    await _notificationService.CreateAsync(new CreateNotificationDto
                    {
                        RecipientUserId = employee.UserId,
                        Title = "Special Leave Granted",
                        Message = $"A {dto.Type} leave has been granted from {dto.StartDate:MMM dd, yyyy} to {leave.EndDate:MMM dd, yyyy} ({leave.TotalDays} days).",
                        Type = NotificationType.Success,
                        Priority = NotificationPriority.Normal,
                        Module = "Leave",
                        EntityType = "EmployeeSpecialLeave",
                        EntityId = leave.Id
                    }, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                // Q5: silent loss is unacceptable — the failure is recorded
                // independently; the committed operation is never rolled back.
                _logger.LogError(ex,
                    "Special leave notification failed after commit for entity {EntityId}.",
                    leave.Id);
            }


            var result =
                await _queries.GetByIdAsync(
                    leave.Id,
                    cancellationToken);



            return Result<SpecialLeaveDto>.Succeeded(
                result!);
        }
        finally
        {
            gateLease.Dispose();
        }
    }

    /// <summary>
    /// Q7 Option B (Agent 2): duplicate-submission replay, executed under the
    /// employee gate before any write. Returns <c>null</c> when the key was
    /// never used (proceed with the operation), a Success carrying the
    /// persisted original result for a same-employee duplicate, or a Failure
    /// when the key was used for a different employee's operation.
    /// </summary>
    private async Task<Result<SpecialLeaveDto>?> TryReplayIdempotentCreateAsync(
        int employeeId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var existing =
            await _context.EmployeeSpecialLeaveOperationSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.OperationCorrelationReference == idempotencyKey,
                cancellationToken);

        if (existing == null)
        {
            return null;
        }

        if (existing.EmployeeId != employeeId)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Idempotency key was already used for a different operation.");
        }

        var persisted = await _queries.GetByIdAsync(
            existing.SpecialLeaveId,
            cancellationToken);

        if (persisted == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Duplicate request detected, but the original operation result is unavailable. Please retry.");
        }

        return Result<SpecialLeaveDto>.Succeeded(
            persisted,
            "Duplicate request; the original operation result is returned.");
    }


    public async Task<Result<SpecialLeaveDto>> CancelAsync(
     int id,
     string userId,
     CancellationToken cancellationToken = default)
    {
        // Projection-only read: no tracked entity, so the flow below always
        // performs a fresh load inside the gate + transaction (Q6 design §3.1).
        var employeeId = await _context.EmployeeSpecialLeaves
            .Where(x => x.Id == id)
            .Select(x => (int?)x.EmployeeId)
            .FirstOrDefaultAsync(cancellationToken);

        if (employeeId == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Special leave not found");
        }

        var gateLease = await _gate.TryEnterAsync(
            employeeId.Value,
            cancellationToken);

        if (gateLease == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Another special leave operation for this employee is in progress. Please retry.");
        }

        try
        {
            // Q5: balance reversal and the status flip commit together or
            // not at all.
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken);

            EmployeeSpecialLeave leave;

            try
            {
                // Fresh tracked load inside the gate + transaction; identity
                // resolution cannot serve a stale instance because nothing
                // loaded this entity earlier in this flow.
                leave = await _context.EmployeeSpecialLeaves
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

                if (leave == null)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave not found");
                }

                // Q7 safeguard: state validation BEFORE any balance mutation,
                // so a duplicate cancel performs zero balance writes.
                if (leave.Status != SpecialLeaveStatus.Approved)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Only approved requests can be cancelled");
                }

                // Q9 (Agent 3): unified UTC date-only clock — no reliance on
                // the local device timezone anywhere in lifecycle decisions.
                var today = DateOnly.FromDateTime(DateTime.UtcNow);

                // Q12: special leave is NOT cancellable after it has ended.
                // EndDate is inclusive, so a cancel ON the EndDate day is
                // still "while in progress" and only strictly-after rejects.
                if (today > leave.EndDate)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave cannot be cancelled after it has ended.");
                }

                // Q12: mid-leave (or starts-today) cancel cancels only the
                // remaining future portion — EndDate = cancellation date,
                // original StartDate preserved, TotalDays = the actual
                // elapsed inclusive calendar-day span (Q10 unit). Before
                // start: no date mutation at all.
                if (today >= leave.StartDate)
                {
                    leave.EndDate = today;

                    // DayNumber difference == (today - StartDate).Days:
                    // DateOnly has no DateOnly-DateOnly subtraction operator,
                    // DayNumber is the days-since-0001-01-01 ordinal.
                    leave.TotalDays =
                        today.DayNumber - leave.StartDate.DayNumber + 1;
                }

                // Q4 + Q12 composition: balance reversal below stays the FULL
                // snapshot replay — Q4 forbids any recalculation using the
                // cancellation date; Q12 governs dates only (attendance /
                // elapsed-day fixes route through Attendance Correction).
                var operationSnapshot =
                    await _snapshotStore.GetAsync(
                        leave.Id,
                        cancellationToken);

                if (operationSnapshot != null)
                {
                    // Q3/Q4/Q14/Q2: reverse exactly what this operation recorded.
                    await ReverseFromSnapshotAsync(
                        operationSnapshot,
                        userId,
                        cancellationToken);
                }
                else
                {
                    // Legacy special leave created before the operation-snapshot
                    // mechanism: no provenance exists, so keep the historical
                    // whole-leave re-apply behavior for pre-migration rows only.
                    await ReApplyOverlappingLeaveBalancesAsync(
                        leave.EmployeeId,
                        leave.StartDate,
                        leave.EndDate,
                        cancellationToken);
                }

                await _context.SaveChangesAsync(cancellationToken);

                leave.Status = SpecialLeaveStatus.Cancelled;

                leave.ModifiedBy = userId;

                leave.ModifiedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                return Result<SpecialLeaveDto>.Failure(
                    "The leave balance was modified by another operation. Please retry.");
            }
            catch
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                throw;
            }

            await transaction.CommitAsync(cancellationToken);

            // Q5 (Agent 4): audit strictly AFTER commit, outside the
            // transaction — recorded independently, never a rollback cause.
            try
            {
                await _auditService.LogAsync(
                    AuditActions.Cancel,
                    nameof(EmployeeSpecialLeave),
                    leave.Id.ToString(),
                    null,
                    new
                    {
                        leave.EmployeeId,
                        leave.Type,
                        leave.StartDate,
                        leave.EndDate,
                        leave.Status,
                        leave.ModifiedBy
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Special leave audit logging failed after commit for entity {EntityId}.",
                    leave.Id);
            }

            // Q5: notification strictly AFTER commit, inside try/catch.
            try
            {
                var employee = await _context.Employees
                    .Include(x => x.User)
                    .FirstOrDefaultAsync(x => x.Id == leave.EmployeeId, cancellationToken);

                if (employee is not null)
                {
                    await _notificationService.CreateAsync(new CreateNotificationDto
                    {
                        RecipientUserId = employee.UserId,
                        Title = "Special Leave Cancelled",
                        Message = $"Your {leave.Type} leave from {leave.StartDate:MMM dd, yyyy} to {leave.EndDate:MMM dd, yyyy} ({leave.TotalDays} days) has been cancelled.",
                        Type = NotificationType.Info,
                        Priority = NotificationPriority.Normal,
                        Module = "Leave",
                        EntityType = "EmployeeSpecialLeave",
                        EntityId = leave.Id
                    }, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                // Q5: silent loss is unacceptable — the failure is recorded
                // independently; the committed operation is never rolled back.
                _logger.LogError(ex,
                    "Special leave notification failed after commit for entity {EntityId}.",
                    leave.Id);
            }

            var result = await _queries.GetByIdAsync(
                id,
                cancellationToken);

            return Result<SpecialLeaveDto>.Succeeded(result!);
        }
        finally
        {
            gateLease.Dispose();
        }
    }

    /// <summary>
    /// Q11/Q12 (Agent 3) + D3 (Window 4): edits ONLY the StartDate of an
    /// approved special leave that has not started yet. Flow mirrors
    /// <see cref="CancelAsync"/>: projection-only read → employee gate →
    /// transaction → fresh tracked load → ordered validations → reverse
    /// the previous balance effect from the operation snapshot (Q3/Q4
    /// exact recorded values) → rebuild + replace the snapshot for the
    /// new window → commit. Two saves inside ONE transaction make the
    /// whole reverse-and-reapply atomic (a failure before commit rolls
    /// back everything; repeats never stack — D3.8). No idempotency key
    /// (a retried edit reverses the persisted snapshot first), no
    /// notification (not required by any decision); audit runs
    /// post-commit (Q5, Agent 4) and includes the previous StartDate
    /// (D3.7).
    /// </summary>
    public async Task<Result<SpecialLeaveDto>> UpdateAsync(
        int id,
        string userId,
        UpdateSpecialLeaveDto dto,
        CancellationToken cancellationToken = default)
    {
        // Projection-only read: no tracked entity, so the flow below always
        // performs a fresh load inside the gate + transaction (same shape as
        // CancelAsync).
        var employeeId = await _context.EmployeeSpecialLeaves
            .Where(x => x.Id == id)
            .Select(x => (int?)x.EmployeeId)
            .FirstOrDefaultAsync(cancellationToken);

        if (employeeId == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Special leave not found");
        }

        var gateLease = await _gate.TryEnterAsync(
            employeeId.Value,
            cancellationToken);

        if (gateLease == null)
        {
            return Result<SpecialLeaveDto>.Failure(
                "Another special leave operation for this employee is in progress. Please retry.");
        }

        try
        {
            // Q5 shape (Agent 2): the date mutation commits atomically; a
            // failure between begin and commit rolls back.
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken);

            EmployeeSpecialLeave leave;

            DateOnly previousStartDate;

            try
            {
                // Fresh tracked load inside the gate + transaction.
                var loaded = await _context.EmployeeSpecialLeaves
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

                if (loaded == null)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave not found");
                }

                leave = loaded;

                // Q11: only approved requests are editable.
                if (leave.Status != SpecialLeaveStatus.Approved)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Only approved requests can be edited");
                }

                // Q9: unified UTC date-only clock.
                var today = DateOnly.FromDateTime(DateTime.UtcNow);

                // Q11: NO editing on or after Special Leave StartDate.
                if (today >= leave.StartDate)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave cannot be edited on or after its start date.");
                }

                // Q11 coherence: after the edit the leave must still not
                // have started, so the new StartDate must be in the future.
                if (dto.StartDate <= today)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "The new start date must be in the future.");
                }

                // Q11: duration fixed (TotalDays unchanged); EndDate
                // recalculated from the original duration — inclusive
                // arithmetic, same shape as CalculateBereavementLeavePeriod.
                var newEndDate =
                    dto.StartDate.AddDays(leave.TotalDays - 1);

                // D3: the recorded operation snapshot is the ONLY safe
                // source for reversing the previous balance effect (Q3/Q4
                // require the exact recorded values, never a
                // recomputation from today's rules). Legacy rows without
                // a snapshot have no recorded values — never guess;
                // cancel-and-recreate stays the safe path for those.
                var snapshot = await _snapshotStore.GetAsync(
                    leave.Id,
                    cancellationToken);

                if (snapshot == null)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "This special leave has no recorded operation snapshot and cannot be edited safely. Cancel it and create a new request instead.");
                }

                // Special-special overlap excluding self.
                if (await HasOverlappingSpecialLeaveAsync(
                        leave.EmployeeId,
                        dto.StartDate,
                        newEndDate,
                        leave.Id,
                        cancellationToken))
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Employee already has another special leave during this period.");
                }

                // Q8/D4 (Agent 4): re-validate the per-request cap AFTER the
                // permitted StartDate edit — inside the transaction, after
                // Agent 3's ordered validations, before any mutation.
                var policy =
                    await _context.LeavePolicies
                    .FirstOrDefaultAsync(
                        x => x.LeaveType == (LeaveType)leave.Type,
                        cancellationToken);

                if (policy == null)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Leave policy not found");
                }

                if (policy.MaximumDaysPerRequest <= 0)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Special leave requests are not allowed by the leave policy for this type.");
                }

                if (leave.TotalDays > policy.MaximumDaysPerRequest)
                {
                    return Result<SpecialLeaveDto>.Failure(
                        "Leave duration exceeds the policy maximum allowed days per request.");
                }

                // D3 (Window 4; supersedes the Window 2 C-2 balance-impact
                // guard): reverse the previous balance effect using the
                // existing Q3/Q4 snapshot rules — re-deduct exactly the
                // RestoredDays recorded at apply (no clamp, no
                // recomputation) and reactivate only the regular leaves
                // THIS operation cancelled (provenance-scoped; D1 rows).
                await ReverseFromSnapshotAsync(
                    snapshot,
                    userId,
                    cancellationToken);

                // SaveChanges #1: persist the reversal so the re-apply
                // builder's Status == Approved overlap query sees the
                // restored leaves and balances start from their pre-apply
                // values. Two saves inside ONE transaction is the same
                // atomic pattern CreateAsync uses (D3.6/D3.9: a failure
                // before commit rolls back the whole reverse-and-reapply).
                await _context.SaveChangesAsync(cancellationToken);

                // Q11 mutation: only StartDate moves; duration fixed;
                // EndDate recalculated; audit stamps in UTC (Q9).
                previousStartDate = leave.StartDate;

                leave.StartDate = dto.StartDate;

                leave.EndDate = newEndDate;

                leave.ModifiedBy = userId;

                leave.ModifiedOn = DateTime.UtcNow;

                // D3: rebuild the operation snapshot for the new window —
                // fresh overlap distribution, Q4 balance impacts and D1
                // cancellation provenance — then replace this operation's
                // snapshot children. ReplaceApplyAsync preserves the
                // parent identity, AppliedOn and
                // OperationCorrelationReference. Repeated/retried edits
                // never stack cumulative deductions: each edit fully
                // reverses the persisted snapshot first (D3.8).
                var updatedSnapshot =
                    await BuildAndApplyOperationSnapshotAsync(
                        leave,
                        userId,
                        cancellationToken);

                await _snapshotStore.ReplaceApplyAsync(
                    updatedSnapshot,
                    cancellationToken);

                // SaveChanges #2: date mutation + new balance effects +
                // cancellations + replaced snapshot persist together;
                // the commit below makes the whole reverse-and-reapply
                // one atomic operation (D3.6).
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                return Result<SpecialLeaveDto>.Failure(
                    "The leave balance was modified by another operation. Please retry.");
            }
            catch
            {
                await transaction.RollbackAsync(
                    CancellationToken.None);

                throw;
            }

            await transaction.CommitAsync(cancellationToken);

            // Q5 (Agent 4): audit strictly AFTER commit, outside the
            // transaction — recorded independently, never a rollback cause.
            try
            {
                await _auditService.LogAsync(
                    AuditActions.Update,
                    nameof(EmployeeSpecialLeave),
                    leave.Id.ToString(),
                    null,
                    new
                    {
                        leave.EmployeeId,
                        leave.Type,
                        PreviousStartDate = previousStartDate,
                        leave.StartDate,
                        leave.EndDate,
                        leave.TotalDays,
                        leave.ModifiedBy
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Special leave audit logging failed after commit for entity {EntityId}.",
                    leave.Id);
            }

            var result = await _queries.GetByIdAsync(
                leave.Id,
                cancellationToken);

            return Result<SpecialLeaveDto>.Succeeded(result!);
        }
        finally
        {
            gateLease.Dispose();
        }
    }

    //====================Helpers=======================


    private static (DateOnly EndDate, int TotalDays)
    CalculateBereavementLeavePeriod(
      DateOnly startDate,
      int policyDays)
    {
        if (policyDays <= 0)
            return (startDate, 0);


        var totalDays = policyDays;


        var endDate =
            startDate.AddDays(totalDays - 1);


        return (
            endDate,
            totalDays
        );
    }

    private static (DateOnly EndDate, int TotalDays)
    CalculateMarriageLeavePeriod(
    DateOnly startDate,
    int policyDays)
    {
        if (policyDays <= 0)
            return (startDate, 0);


        var totalDays = policyDays;


        var endDate =
            startDate.AddDays(totalDays - 1);


        return (
            endDate,
            totalDays
        );
    }

    private async Task<bool> HasOverlappingSpecialLeaveAsync(
    int employeeId,
    DateOnly startDate,
    DateOnly endDate,
    int? excludeLeaveId = null,
    CancellationToken cancellationToken = default)
    {
        return await _context.EmployeeSpecialLeaves
            .AnyAsync(x =>
                x.EmployeeId == employeeId &&
                x.Status == SpecialLeaveStatus.Approved &&
                (!excludeLeaveId.HasValue || x.Id != excludeLeaveId.Value) &&
                startDate <= x.EndDate &&
                endDate >= x.StartDate,
                cancellationToken);
    }

    private async Task<SpecialLeaveOperationSnapshotDto>
        BuildAndApplyOperationSnapshotAsync(
            EmployeeSpecialLeave leave,
            string userId,
            CancellationToken cancellationToken)
    {
        // Q1: one operation snapshot per Special Leave operation, written
        // together with the balance changes it performs (same SaveChanges).
        var snapshot = new SpecialLeaveOperationSnapshotDto
        {
            SpecialLeaveId = leave.Id,
            EmployeeId = leave.EmployeeId,
            AppliedOn = DateTime.UtcNow
        };

        var overlappingLeaves =
            await _context.EmployeeLeaves
            .Where(x =>
                x.EmployeeId == leave.EmployeeId &&
                x.Status == LeaveStatus.Approved &&
                x.StartDate <= leave.EndDate &&
                x.EndDate >= leave.StartDate)
            .ToListAsync(cancellationToken);

        if (overlappingLeaves.Count == 0)
        {
            return snapshot;
        }

        var otherSpecialRanges =
            await _context.EmployeeSpecialLeaves
            .Where(x =>
                x.EmployeeId == leave.EmployeeId &&
                x.Status == SpecialLeaveStatus.Approved &&
                x.Id != leave.Id)
            .Select(x => new { x.StartDate, x.EndDate })
            .ToListAsync(cancellationToken);

        var holidays =
            await _context.Holidays
            .Where(x =>
                x.StartDate <= leave.EndDate &&
                x.EndDate >= leave.StartDate)
            .ToListAsync(cancellationToken);

        var restoredByTypeAndYear =
            new Dictionary<(LeaveType LeaveType, int Year), int>();

        foreach (var regularLeave in overlappingLeaves)
        {
            // Q14: original per-day leave-type distribution of this leave.
            var attribution =
                AttributeOverlappingDays(
                    regularLeave,
                    leave,
                    otherSpecialRanges
                        .Select(x => (x.StartDate, x.EndDate))
                        .ToList(),
                    holidays);

            foreach (var (leaveType, days) in attribution)
            {
                if (days <= 0)
                {
                    continue;
                }

                // Provenance: original overlapping days per leave and type (Q1).
                snapshot.Overlaps.Add(new SpecialLeaveOverlapDto
                {
                    EmployeeLeaveId = regularLeave.Id,
                    LeaveType = leaveType,
                    Days = days
                });

                var year = regularLeave.StartDate.Year;
                var key = (leaveType, year);

                var restored =
                    await RestoreBalanceDaysAsync(
                        leave.EmployeeId,
                        leaveType,
                        year,
                        days,
                        cancellationToken);

                restoredByTypeAndYear[key] =
                    restoredByTypeAndYear.GetValueOrDefault(key) + restored;
            }
        }

        // Q4 payload: the amount actually restored per type/year, for exact
        // re-deduction on cancel (post-clamp delta, never a recomputation).
        foreach (var entry in restoredByTypeAndYear)
        {
            if (entry.Value <= 0)
            {
                continue;
            }

            snapshot.BalanceImpacts.Add(new SpecialLeaveBalanceImpactDto
            {
                LeaveType = entry.Key.LeaveType,
                Year = entry.Key.Year,
                RestoredDays = entry.Value
            });
        }

        // D1/Q2 (Window 4): cancel the eligible overlapping regular leaves
        // and record their provenance in THIS operation's snapshot, so the
        // existing consumer (ReverseFromSnapshotAsync) restores exactly
        // these leaves - and only these - when this Special Leave is
        // cancelled. Balance arithmetic (Q1/Q4/Q14) is untouched above:
        // this is a status write plus provenance rows only.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        foreach (var regularLeave in overlappingLeaves)
        {
            // Eligibility = "not started", using the repo's own convention:
            // EmployeeLeaveService rejects cancelling a leave when
            // today >= leave.StartDate ("already started"), so a regular
            // leave is eligible iff its StartDate is strictly AFTER today
            // (UTC date-only, Q9). Started leaves (StartDate <= today,
            // including a leave starting today) stay Approved (matrix B4).
            if (regularLeave.StartDate <= today)
            {
                continue;
            }

            var priorStatus = regularLeave.Status;

            regularLeave.Status = LeaveStatus.Cancelled;

            regularLeave.ModifiedBy = userId;

            regularLeave.ModifiedOn = DateTime.UtcNow;

            // Provenance (D1.3): one row per cancelled regular leave,
            // persisted by the existing RecordApplyAsync (store lines
            // 63-71) together with the balances and status flips in the
            // same SaveChanges below.
            snapshot.Cancellations.Add(new SpecialLeaveCancellationEffectDto
            {
                EmployeeLeaveId = regularLeave.Id,
                PriorStatus = priorStatus,
                CancelledOn = DateTime.UtcNow
            });
        }

        return snapshot;
    }

    private async Task<int> RestoreBalanceDaysAsync(
        int employeeId,
        LeaveType leaveType,
        int year,
        int days,
        CancellationToken cancellationToken)
    {
        var balance =
            await _context.EmployeeLeaveBalances
            .FirstOrDefaultAsync(x =>
                x.EmployeeId == employeeId &&
                x.LeaveType == leaveType &&
                x.Year == year,
                cancellationToken);

        if (balance == null || balance.UsedDays <= 0)
        {
            return 0;
        }

        var restored = Math.Min(days, balance.UsedDays);

        balance.UsedDays -= restored;

        return restored;
    }

    private static List<(LeaveType LeaveType, int Days)>
        AttributeOverlappingDays(
            EmployeeLeave regularLeave,
            EmployeeSpecialLeave specialLeave,
            IReadOnlyList<(DateOnly StartDate, DateOnly EndDate)> otherSpecialRanges,
            IReadOnlyList<Holiday> holidays)
    {
        // Pool: working dates of the regular leave (Friday/holiday excluded,
        // same rule its counters were produced with) that no other approved
        // special leave already owns, so no day is attributed twice.
        var poolDates = new List<DateOnly>();

        for (var date = regularLeave.StartDate;
             date <= regularLeave.EndDate;
             date = date.AddDays(1))
        {
            if (date.DayOfWeek == DayOfWeek.Friday)
            {
                continue;
            }

            if (holidays.Any(x => x.StartDate <= date && x.EndDate >= date))
            {
                continue;
            }

            if (otherSpecialRanges.Any(x =>
                    x.StartDate <= date && x.EndDate >= date))
            {
                continue;
            }

            poolDates.Add(date);
        }

        var counters = new List<(LeaveType LeaveType, int Days)>();

        void AddCounter(LeaveType type, int days)
        {
            if (days > 0 &&
                type != LeaveType.Unpaid &&
                !counters.Any(x => x.LeaveType == type))
            {
                counters.Add((type, days));
            }
        }

        // Primary leave type first, then the remaining balance-consuming
        // counters in enum order; Unpaid consumes no balance.
        AddCounter(
            regularLeave.LeaveType,
            DaysOfType(regularLeave, regularLeave.LeaveType));
        AddCounter(LeaveType.Annual, regularLeave.AnnualDays);
        AddCounter(LeaveType.Sick, regularLeave.SickDays);
        AddCounter(LeaveType.Emergency, regularLeave.EmergencyDays);

        // Deterministic date-order allocation of the leave's counters over
        // its pool dates (primary type occupies the earlier dates).
        var allocation = new Dictionary<DateOnly, LeaveType>();
        var index = 0;

        foreach (var counter in counters)
        {
            for (var i = 0;
                 i < counter.Days && index < poolDates.Count;
                 i++, index++)
            {
                allocation[poolDates[index]] = counter.LeaveType;
            }
        }

        var overlapCounts = new Dictionary<LeaveType, int>();

        foreach (var date in poolDates)
        {
            if (date < specialLeave.StartDate ||
                date > specialLeave.EndDate)
            {
                continue;
            }

            if (!allocation.TryGetValue(date, out var consumedBy))
            {
                continue;
            }

            overlapCounts[consumedBy] =
                overlapCounts.GetValueOrDefault(consumedBy) + 1;
        }

        return overlapCounts
            .Select(x => (LeaveType: x.Key, Days: x.Value))
            .OrderBy(x => x.LeaveType)
            .ToList();
    }

    private static int DaysOfType(EmployeeLeave leave, LeaveType type)
    {
        return type switch
        {
            LeaveType.Annual => leave.AnnualDays,
            LeaveType.Sick => leave.SickDays,
            LeaveType.Emergency => leave.EmergencyDays,
            _ => 0
        };
    }

    private async Task ReverseFromSnapshotAsync(
        SpecialLeaveOperationSnapshotDto snapshot,
        string userId,
        CancellationToken cancellationToken)
    {
        // Q4: re-deduct exactly the amount actually restored at apply time,
        // to the recorded balance row (type + year). No clamp, no date
        // logic, no recomputation from current state (Q3).
        foreach (var impact in snapshot.BalanceImpacts)
        {
            if (impact.RestoredDays <= 0)
            {
                continue;
            }

            var balance =
                await _context.EmployeeLeaveBalances
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == snapshot.EmployeeId &&
                    x.LeaveType == impact.LeaveType &&
                    x.Year == impact.Year,
                    cancellationToken);

            if (balance != null)
            {
                balance.UsedDays += impact.RestoredDays;
            }
        }

        // Q2: reactivate only regular leaves this exact operation cancelled,
        // restoring the status recorded before the cancellation.
        foreach (var cancellation in snapshot.Cancellations)
        {
            var regularLeave =
                await _context.EmployeeLeaves
                .FirstOrDefaultAsync(
                    x => x.Id == cancellation.EmployeeLeaveId,
                    cancellationToken);

            if (regularLeave == null ||
                regularLeave.Status != LeaveStatus.Cancelled)
            {
                continue;
            }

            regularLeave.Status = cancellation.PriorStatus;

            regularLeave.ModifiedBy = userId;

            regularLeave.ModifiedOn = DateTime.UtcNow;
        }
    }


    private async Task ReApplyOverlappingLeaveBalancesAsync(
    int employeeId,
    DateOnly startDate,
    DateOnly endDate,
    CancellationToken cancellationToken)
    {
        var leaves =
            await _context.EmployeeLeaves
            .Where(x =>
                x.EmployeeId == employeeId &&
                x.Status == LeaveStatus.Approved &&
                x.StartDate <= endDate &&
                x.EndDate >= startDate)
            .ToListAsync(cancellationToken);



        foreach (var leave in leaves)
        {
            if (leave.LeaveType == LeaveType.Annual)
            {
                var balance =
                    await _context.EmployeeLeaveBalances
                    .FirstOrDefaultAsync(x =>
                        x.EmployeeId == employeeId &&
                        x.LeaveType == LeaveType.Annual &&
                        x.Year == leave.StartDate.Year,
                        cancellationToken);


                if (balance != null)
                {
                    balance.UsedDays += leave.TotalDays;
                }
            }



            if (leave.SickDays > 0)
            {
                var balance =
                    await _context.EmployeeLeaveBalances
                    .FirstOrDefaultAsync(x =>
                        x.EmployeeId == employeeId &&
                        x.LeaveType == LeaveType.Sick &&
                        x.Year == leave.StartDate.Year,
                        cancellationToken);


                if (balance != null)
                {
                    balance.UsedDays += leave.SickDays;
                }
            }



            if (leave.EmergencyDays > 0)
            {
                var balance =
                    await _context.EmployeeLeaveBalances
                    .FirstOrDefaultAsync(x =>
                        x.EmployeeId == employeeId &&
                        x.LeaveType == LeaveType.Emergency &&
                        x.Year == leave.StartDate.Year,
                        cancellationToken);


                if (balance != null)
                {
                    balance.UsedDays += leave.EmergencyDays;
                }
            }
        }
    }
}