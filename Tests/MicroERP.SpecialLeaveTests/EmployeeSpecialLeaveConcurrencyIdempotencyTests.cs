using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Agent 2 scenarios for the Window-3 transaction/concurrency/idempotency
/// design (report §3): gate serialization, per-employee non-blocking,
/// lost-update prevention, duplicate-key replay, mismatched-key rejection,
/// rollback/no-partial-state and safe retry.
///
/// InMemory limitation (report §6): the InMemory provider executes
/// transaction Begin/Commit/Rollback as no-ops, so atomicity is verified
/// through the derived TransactionCounter (Begin/Commit/Rollback counts)
/// plus store-state assertions; on SQL Server the same code paths are
/// covered by a real transaction.
/// </summary>
public sealed class EmployeeSpecialLeaveConcurrencyIdempotencyTests
{
    // Relative equivalent of the original November 2026 layout (verified
    // by the Window 2 fixture: regular window, special overlapping it one
    // day in, second special far away): the same shape is preserved on any
    // run date AND every special StartDate stays in the future — D4
    // (Window 4) rejects past special-leave creates, so absolute 2026
    // dates would now fail. Scenario relationships are unchanged:
    // AnnualStart..AnnualEnd (3 days) overlapped by SpecialStart (7-day
    // bereavement span), DecemberStart non-overlapping and later.
    private static readonly DateOnly Today =
        DateOnly.FromDateTime(DateTime.UtcNow);
    private static readonly DateOnly AnnualStart = Today.AddDays(5);
    private static readonly DateOnly AnnualEnd = AnnualStart.AddDays(2);
    private static readonly DateOnly SpecialStart = AnnualStart.AddDays(1);
    private static readonly DateOnly DecemberStart = Today.AddDays(30);
    private static readonly int Year = AnnualStart.Year;

    private const string HrUser = "hr-user";

    private static CreateSpecialLeaveDto Dto(
        SpecialLeaveTestHarness harness,
        DateOnly startDate)
    {
        return harness.NewCreateDto(
            SpecialLeaveType.BereavementFirstDegree,
            startDate);
    }

    // ------------------------------------------------------------------
    // Scenario 1: same-employee contention serializes; a bounded gate
    // timeout becomes a Failure BEFORE the transaction and before any
    // write (gate -> idempotency -> transaction ordering, design §3.1).
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_SameEmployee_WhenGateHeld_ReturnsGateTimeoutFailure_BeforeAnyWrite()
    {
        var gate = new EmployeeSpecialLeaveOperationGate(
            TimeSpan.FromMilliseconds(100));
        using var harness = new SpecialLeaveTestHarness(
            gate: gate,
            countTransactions: true);

        var employeeId = harness.SeedEmployee();

        var held = await gate.TryEnterAsync(employeeId);
        Assert.NotNull(held);

        var result = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(harness, SpecialStart));

        Assert.False(result.Success);
        Assert.Equal(
            "Another special leave operation for this employee is in progress. Please retry.",
            result.Message);

        // The gate rejected the call before BeginTransactionAsync ran and
        // before anything was written.
        Assert.Equal(0, harness.TransactionCounter!.Begun);
        Assert.Equal(0, harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(
            0,
            harness.Context.EmployeeSpecialLeaveOperationSnapshots.Count());

        held.Dispose();
    }

    // Scenario 1 (parallel half): two concurrent creates for the SAME
    // employee both succeed — the gate serializes them, neither fails.
    [Fact]
    public async Task Create_ParallelSameEmployee_BothOperationsSucceed_SerializedByGate()
    {
        using var h1 = new SpecialLeaveTestHarness();
        using var h2 = h1.CreateSiblingHarness();

        var employeeId = h1.SeedEmployee();

        var first = h1.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(h1, SpecialStart));
        var second = h2.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(h2, DecemberStart));

        var results = await Task.WhenAll(first, second);

        Assert.All(results, r => Assert.True(r.Success, r.Message));
        Assert.NotEqual(results[0].Data!.Id, results[1].Data!.Id);
        Assert.Equal(2, h1.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(
            2,
            h1.Context.EmployeeSpecialLeaveOperationSnapshots.Count());
    }

    // ------------------------------------------------------------------
    // Scenario 2: the gate is per employee — a different employee's
    // operation must proceed even while another employee's lease is held
    // and the acquire timeout is tiny (a global lock would fail here).
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_DifferentEmployee_ProceedsWhileAnotherEmployeesGateIsHeld()
    {
        var gate = new EmployeeSpecialLeaveOperationGate(
            TimeSpan.FromMilliseconds(100));
        using var harness = new SpecialLeaveTestHarness(gate: gate);

        var busyEmployeeId = harness.SeedEmployee();
        var otherEmployeeId = harness.SeedEmployee();

        var held = await gate.TryEnterAsync(busyEmployeeId);
        Assert.NotNull(held);

        var result = await harness.Service.CreateAsync(
            otherEmployeeId,
            HrUser,
            Dto(harness, SpecialStart));

        Assert.True(result.Success, result.Message);

        held.Dispose();
    }

    // ------------------------------------------------------------------
    // Scenario 3: lost-update prevention. This context tracks the balance
    // (concurrency token = 3); a sibling scope bumps the store row to 20
    // afterwards; the create's balance update must fail with the
    // concurrency message, commit nothing and leave the concurrent value
    // intact.
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_WhenBalanceModifiedConcurrently_ReturnsConcurrencyFailure_WithoutCommit()
    {
        using var h1 = new SpecialLeaveTestHarness(countTransactions: true);

        var employeeId = h1.SeedEmployee();
        h1.SeedBalance(employeeId, LeaveType.Annual, Year, usedDays: 3);
        h1.SeedApprovedLeave(
            employeeId,
            LeaveType.Annual,
            AnnualStart,
            AnnualEnd,
            annualDays: 3,
            sickDays: 0,
            emergencyDays: 0,
            unpaidDays: 0,
            totalDays: 3);

        // Concurrent writer on another scope AFTER h1 already tracks the
        // balance: store row 3 -> 20 while h1's original value stays 3.
        using var h2 = h1.CreateSiblingHarness();
        var storeBalance = h2.GetBalance(employeeId, LeaveType.Annual, Year);
        storeBalance.UsedDays = 20;
        h2.Context.SaveChanges();

        var result = await h1.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(h1, SpecialStart));

        Assert.False(result.Success);
        Assert.Equal(
            "The leave balance was modified by another operation. Please retry.",
            result.Message);

        var counter = h1.TransactionCounter!;
        Assert.Equal(1, counter.Begun);
        Assert.Equal(0, counter.Committed);
        Assert.Equal(1, counter.RolledBack);

        // The concurrent value survived; the failed operation never
        // committed its balance change.
        var survived = h2.Context.EmployeeLeaveBalances
            .AsNoTracking()
            .Single(x =>
                x.EmployeeId == employeeId &&
                x.LeaveType == LeaveType.Annual &&
                x.Year == Year);
        Assert.Equal(20, survived.UsedDays);
    }

    // ------------------------------------------------------------------
    // Scenario 4: duplicate submission with the same idempotency key
    // replays the persisted original result (exact message, same id)
    // with NO second transaction and NO second write.
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_DuplicateIdempotencyKey_ReplaysOriginalResult_WithoutSecondWrite()
    {
        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true);

        var employeeId = harness.SeedEmployee();
        const string key = "dup-key-001";

        var first = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(harness, SpecialStart),
            idempotencyKey: key);

        Assert.True(first.Success, first.Message);
        Assert.Equal(1, harness.TransactionCounter!.Begun);
        Assert.Equal(1, harness.TransactionCounter.Committed);

        var duplicate = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(harness, SpecialStart),
            idempotencyKey: key);

        Assert.True(duplicate.Success, duplicate.Message);
        Assert.Equal(
            "Duplicate request; the original operation result is returned.",
            duplicate.Message);
        Assert.Equal(first.Data!.Id, duplicate.Data!.Id);

        // Replay runs under the gate but BEFORE the transaction: no
        // second begin/commit, exactly one leave and one snapshot.
        Assert.Equal(1, harness.TransactionCounter.Begun);
        Assert.Equal(1, harness.TransactionCounter.Committed);
        Assert.Equal(1, harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(
            1,
            harness.Context.EmployeeSpecialLeaveOperationSnapshots.Count());

        var snapshot = harness.Context.EmployeeSpecialLeaveOperationSnapshots
            .Single();
        Assert.Equal(key, snapshot.OperationCorrelationReference);
    }

    // ------------------------------------------------------------------
    // Scenario 5: the same key used for a DIFFERENT employee's operation
    // is rejected with the mismatch message and writes nothing for the
    // second employee.
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_IdempotencyKeyReusedForDifferentEmployee_IsRejected()
    {
        using var harness = new SpecialLeaveTestHarness();

        var firstEmployee = harness.SeedEmployee();
        var secondEmployee = harness.SeedEmployee();
        const string sharedKey = "shared-key-001";

        var first = await harness.Service.CreateAsync(
            firstEmployee,
            HrUser,
            Dto(harness, SpecialStart),
            idempotencyKey: sharedKey);
        Assert.True(first.Success, first.Message);

        var second = await harness.Service.CreateAsync(
            secondEmployee,
            HrUser,
            Dto(harness, DecemberStart),
            idempotencyKey: sharedKey);

        Assert.False(second.Success);
        Assert.Equal(
            "Idempotency key was already used for a different operation.",
            second.Message);

        // Nothing was written for the second employee; only the original
        // employee's leave exists.
        Assert.Equal(
            0,
            harness.Context.EmployeeSpecialLeaves.Count(
                x => x.EmployeeId == secondEmployee));
        Assert.Equal(1, harness.Context.EmployeeSpecialLeaves.Count());
    }

    // ------------------------------------------------------------------
    // Scenario 6: rollback / no partial state. A validation failure that
    // happens INSIDE the transaction opens the transaction but writes
    // nothing and never commits (counters prove the orchestration; the
    // store assertions prove no rows changed).
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_OverlapValidationFailure_OpensTransaction_WritesNothing()
    {
        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true);

        var employeeId = harness.SeedEmployee();

        var first = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(harness, SpecialStart));
        Assert.True(first.Success, first.Message);

        var leavesBefore =
            harness.Context.EmployeeSpecialLeaves.Count();
        var snapshotsBefore =
            harness.Context.EmployeeSpecialLeaveOperationSnapshots.Count();

        // Same period -> overlap validation fails inside the transaction,
        // after BeginTransactionAsync but before the first SaveChanges.
        var overlapping = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            Dto(harness, SpecialStart));

        Assert.False(overlapping.Success);
        Assert.Equal(
            "Employee already has another special leave during this period.",
            overlapping.Message);

        var counter = harness.TransactionCounter!;
        Assert.Equal(2, counter.Begun);   // first + failed second
        Assert.Equal(1, counter.Committed); // only the first
        Assert.Equal(1, counter.RolledBack); // failed attempt ended w/o commit

        Assert.Equal(
            leavesBefore,
            harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(
            snapshotsBefore,
            harness.Context.EmployeeSpecialLeaveOperationSnapshots.Count());
    }

    // ------------------------------------------------------------------
    // Scenario 7: safe retry. A gate timeout does NOT consume the
    // idempotency key; the retry with the same key succeeds, and a later
    // duplicate of that key replays the original result — exactly one
    // leave row in the end.
    // ------------------------------------------------------------------
    [Fact]
    public async Task Create_GateTimeout_DoesNotConsumeIdempotencyKey_RetryThenReplaySucceed()
    {
        var gate = new EmployeeSpecialLeaveOperationGate(
            TimeSpan.FromMilliseconds(100));
        using var harness = new SpecialLeaveTestHarness(gate: gate);

        var employeeId = harness.SeedEmployee();
        const string key = "retry-key-001";
        var dto = Dto(harness, SpecialStart);

        var held = await gate.TryEnterAsync(employeeId);
        Assert.NotNull(held);

        var blocked = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            dto,
            idempotencyKey: key);
        Assert.False(blocked.Success);
        Assert.Equal(
            "Another special leave operation for this employee is in progress. Please retry.",
            blocked.Message);

        held.Dispose();

        var retried = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            dto,
            idempotencyKey: key);
        Assert.True(retried.Success, retried.Message);

        var replayed = await harness.Service.CreateAsync(
            employeeId,
            HrUser,
            dto,
            idempotencyKey: key);
        Assert.True(replayed.Success, replayed.Message);
        Assert.Equal(
            "Duplicate request; the original operation result is returned.",
            replayed.Message);
        Assert.Equal(retried.Data!.Id, replayed.Data!.Id);

        Assert.Equal(1, harness.Context.EmployeeSpecialLeaves.Count());
    }
}
