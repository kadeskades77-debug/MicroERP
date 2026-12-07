using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.CarryForwardTests;

public sealed class LeaveCarryForwardGeneratorTests
{
    private static readonly DateOnly ValidFrom =
        new(2027, 1, 1);

    private static readonly DateOnly ValidTo =
        new(2027, 3, 31);


    // =========================================================
    // Eligibility guards
    // =========================================================

    [Fact]
    public async Task EnsurePending_ZeroEligible_CreatesNoRow()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-zero");

        await h.Generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 0,
            ValidFrom,
            ValidTo);

        Assert.Empty(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());
    }

    [Fact]
    public async Task EnsurePending_NegativeEligible_Throws()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-negative");

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => h.Generator.EnsurePendingAsync(
                employeeId,
                LeaveType.Annual,
                sourceYear: 2026,
                eligibleDays: -1,
                ValidFrom,
                ValidTo));

        Assert.Equal("eligibleDays", ex.ParamName);
        Assert.Empty(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());
    }


    // =========================================================
    // Create + idempotency
    // =========================================================

    [Fact]
    public async Task EnsurePending_Positive_CreatesPendingRow()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-create");

        await h.Generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 12,
            ValidFrom,
            ValidTo);

        var row = Assert.Single(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());

        Assert.Equal(CarryForwardStatus.Pending, row.Status);
        Assert.Equal(12, row.EligibleDays);
        Assert.Equal(2026, row.SourceYear);
        Assert.Equal(ValidFrom, row.ValidFrom);
        Assert.Equal(ValidTo, row.ValidTo);
        Assert.Null(row.ApprovedDays);
    }

    [Fact]
    public async Task EnsurePending_SecondCall_IsIdempotent()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-idempotent");

        await h.Generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 12,
            ValidFrom,
            ValidTo);

        // Second call — different eligible days — must NOT duplicate or
        // rewrite the existing pending row.
        await h.Generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 9,
            ValidFrom,
            ValidTo);

        var row = Assert.Single(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());

        Assert.Equal(12, row.EligibleDays);
        Assert.Equal(CarryForwardStatus.Pending, row.Status);
    }


    // =========================================================
    // Duplicate-key race paths (simulated SQL Server failures)
    // =========================================================

    [Fact]
    public async Task EnsurePending_DuplicateKeyRace_ConcurrentWriterWins_Absorbed()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-race-win");

        // "Concurrent writer" sharing the same store — commits its row
        // in the moment our save would have run.
        using var sibling = new ApplicationDbContext(h.Options);

        var raceContext = new RaceSimulationApplicationDbContext(
            h.Options,
            failuresRemaining: 1,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated duplicate key violation",
                    SimulatedSqlException.DuplicateKey(2601)),
            onFailure: () =>
            {
                sibling.EmployeeLeaveCarryForwards.Add(
                    new EmployeeLeaveCarryForward
                    {
                        EmployeeId = employeeId,
                        LeaveType = LeaveType.Annual,
                        SourceYear = 2026,
                        EligibleDays = 7,
                        Status = CarryForwardStatus.Pending,
                        ValidFrom = ValidFrom,
                        ValidTo = ValidTo
                    });

                return sibling.SaveChangesAsync();
            });

        var generator = new LeaveCarryForwardGenerator(raceContext);

        // Must NOT throw — the duplicate race is absorbed as success.
        await generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 12,
            ValidFrom,
            ValidTo);

        var rows = h.Context.EmployeeLeaveCarryForwards
            .Where(x => x.EmployeeId == employeeId)
            .ToList();

        var stored = Assert.Single(rows);

        // Exactly ONE row: the concurrent writer's — our save never
        // reached the store and our tracked entity was detached.
        Assert.Equal(7, stored.EligibleDays);
        Assert.Equal(CarryForwardStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task EnsurePending_DuplicateKeyThenStoreEmpty_RetriesAndSucceeds()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-race-retry");

        var raceContext = new RaceSimulationApplicationDbContext(
            h.Options,
            failuresRemaining: 1,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated duplicate key violation",
                    SimulatedSqlException.DuplicateKey(2601)));

        var generator = new LeaveCarryForwardGenerator(raceContext);

        await generator.EnsurePendingAsync(
            employeeId,
            LeaveType.Annual,
            sourceYear: 2026,
            eligibleDays: 12,
            ValidFrom,
            ValidTo);

        var row = Assert.Single(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());

        Assert.Equal(12, row.EligibleDays);
        Assert.Equal(2, raceContext.SaveAttempts);
    }

    [Fact]
    public async Task EnsurePending_DuplicateKeyOnRetry_Rethrows_WhenRowStillMissing()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-race-rethrow");

        var raceContext = new RaceSimulationApplicationDbContext(
            h.Options,
            failuresRemaining: 2,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated duplicate key violation",
                    SimulatedSqlException.DuplicateKey(2601)));

        var generator = new LeaveCarryForwardGenerator(raceContext);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(
            () => generator.EnsurePendingAsync(
                employeeId,
                LeaveType.Annual,
                sourceYear: 2026,
                eligibleDays: 12,
                ValidFrom,
                ValidTo));

        var sql = ex.InnerException as SqlException;
        Assert.NotNull(sql);
        Assert.Equal(2601, sql!.Number);

        // Both save attempts failed and the row still does not exist —
        // no silent success, nothing left behind.
        Assert.Equal(2, raceContext.SaveAttempts);
        Assert.Empty(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());
    }

    [Fact]
    public async Task EnsurePending_NonDuplicateDbFailure_PropagatesImmediately()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("gen-race-other");

        var raceContext = new RaceSimulationApplicationDbContext(
            h.Options,
            failuresRemaining: 99,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated store failure",
                    new InvalidOperationException("disk full")));

        var generator = new LeaveCarryForwardGenerator(raceContext);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(
            () => generator.EnsurePendingAsync(
                employeeId,
                LeaveType.Annual,
                sourceYear: 2026,
                eligibleDays: 12,
                ValidFrom,
                ValidTo));

        Assert.IsType<InvalidOperationException>(ex.InnerException);

        // Unrelated failures are NOT swallowed and NOT retried.
        Assert.Equal(1, raceContext.SaveAttempts);
        Assert.Empty(
            h.Context.EmployeeLeaveCarryForwards
                .Where(x => x.EmployeeId == employeeId)
                .ToList());
    }
}
