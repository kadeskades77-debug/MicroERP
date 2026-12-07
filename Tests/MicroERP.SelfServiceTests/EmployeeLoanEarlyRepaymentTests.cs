using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Authorization.Requirements;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.SelfServiceTests;

// G6 Wave 1 - Phase 2 Step 7: early-repayment (Rule E) behavioral tests.
// CreateAsync/ApproveEarlyRepaymentAsync use BeginTransactionAsync, so
// these facts join the ephemeral LocalDB collection defined by
// EmployeeLoanCreateTests (fixture rationale documented there). All
// classes sharing the database name stay in this one collection so
// xunit never runs them against the same database in parallel.
[Collection("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanEarlyRepaymentTests
    : IClassFixture<EmployeeLoanCreateTestEnvironment>,
      IDisposable
{
    private readonly EmployeeLoanCreateTestEnvironment _environment;

    private readonly EmployeeLoanCreateHarness _harness;

    public EmployeeLoanEarlyRepaymentTests(
        EmployeeLoanCreateTestEnvironment environment)
    {
        _environment = environment;
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

    private const string TestUserId = "g6-test-user";

    // Suspend/Cancel and the early-repayment claim write user FKs
    // (SuspendedByUserId / CancelledByUserId / ApprovedByUserId ->
    // AspNetUsers, DeleteBehavior.Restrict). Seed the acting user
    // before any flow that persists one of those columns.
    private async Task EnsureUserAsync(string userId)
    {
        var exists = await _harness.Context.Users
            .AnyAsync(x => x.Id == userId);

        if (exists)
        {
            return;
        }

        _harness.Context.Users.Add(new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = userId,
        });

        await _harness.Context.SaveChangesAsync();
    }

    private async Task<int> CreateLoanAsync(
        int employeeId,
        decimal totalAmount,
        decimal installmentAmount)
    {
        await EnsureUserAsync(TestUserId);

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employeeId,
                totalAmount: totalAmount,
                installmentAmount: installmentAmount));

        Assert.True(result.Success, result.Message);
        return result.Data!.Id;
    }

    private async Task<EmployeeLoan> PersistedLoanAsync(int loanId)
    {
        return await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .Include(x => x.Installments)
            .FirstAsync(x => x.Id == loanId);
    }

    private async Task<EmployeeLoanEarlyRepayment> PersistedRequestAsync(
        int requestId)
    {
        return await _harness.Context.EmployeeLoanEarlyRepayments
            .AsNoTracking()
            .FirstAsync(x => x.Id == requestId);
    }

    // Form I (AD-01): the sum of Amount over {Pending, Applied, Paid}
    // equals TotalAmount - EarlyPaidAmount. Valid for Active and
    // Completed loans (the service asserts the same inside its
    // transaction; these helpers re-verify database truth after commit).
    private static void AssertFormI(EmployeeLoan loan)
    {
        var effectiveSum = loan.Installments
            .Where(x =>
                x.Status == LoanInstallmentStatus.Pending ||
                x.Status == LoanInstallmentStatus.Applied ||
                x.Status == LoanInstallmentStatus.Paid)
            .Sum(x => x.Amount);

        Assert.Equal(
            loan.TotalAmount - loan.EarlyPaidAmount,
            effectiveSum);
    }

    private static List<EmployeeLoanInstallment> Replacements(
        EmployeeLoan loan)
    {
        return loan.Installments
            .Where(x => x.RescheduledFromInstallmentId != null)
            .OrderBy(x => x.InstallmentNumber)
            .ToList();
    }

    private static List<EmployeeLoanInstallment> Originals(
        EmployeeLoan loan)
    {
        return loan.Installments
            .Where(x => x.RescheduledFromInstallmentId == null)
            .OrderBy(x => x.InstallmentNumber)
            .ToList();
    }

    private async Task SeedAppliedAsync(
        int loanId,
        int installmentNumber)
    {
        var loan = await _harness.Context.EmployeeLoans
            .Include(x => x.Installments)
            .FirstAsync(x => x.Id == loanId);

        var row = loan.Installments.First(
            x => x.InstallmentNumber == installmentNumber);

        row.Status = LoanInstallmentStatus.Applied;
        row.CollectedAmount = 0m;

        await _harness.Context.SaveChangesAsync();
    }

    private async Task SeedOverCollectionAnomalyAsync(
        int loanId,
        int installmentNumber)
    {
        var loan = await _harness.Context.EmployeeLoans
            .Include(x => x.Installments)
            .FirstAsync(x => x.Id == loanId);

        var row = loan.Installments.First(
            x => x.InstallmentNumber == installmentNumber);

        row.CollectedAmount = row.Amount + 5m;

        await _harness.Context.SaveChangesAsync();
    }

    private async Task SetPendingToSkippedAsync(int loanId)
    {
        var loan = await _harness.Context.EmployeeLoans
            .Include(x => x.Installments)
            .FirstAsync(x => x.Id == loanId);

        foreach (var row in loan.Installments.Where(
                     x => x.Status == LoanInstallmentStatus.Pending))
        {
            row.Status = LoanInstallmentStatus.Skipped;
        }

        await _harness.Context.SaveChangesAsync();
    }


    // =========================================================
    // AD-15 / AD-19 at creation
    // =========================================================

    [Fact]
    public async Task Create_WholePositiveAmount_SucceedsListableAndAudited()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 30m },
            "g6-test-user");

        Assert.True(created.Success, created.Message);
        Assert.Equal(EarlyRepaymentStatus.Pending, created.Data!.Status);
        Assert.Equal(30m, created.Data.Amount);

        var persisted = await PersistedRequestAsync(created.Data.Id);
        Assert.Equal(loanId, persisted.EmployeeLoanId);
        Assert.Equal(EarlyRepaymentStatus.Pending, persisted.Status);
        Assert.Null(persisted.ApprovedAt);
        Assert.Null(persisted.ApprovedByUserId);

        var list = await _harness.Service.GetEarlyRepaymentsAsync(loanId);
        Assert.True(list.Success, list.Message);
        var item = Assert.Single(list.Data!);
        Assert.Equal(created.Data.Id, item.Id);

        Assert.Contains(
            _harness.Audit.Calls,
            c =>
                c.Action == "Create" &&
                c.EntityName == "EmployeeLoanEarlyRepayment" &&
                c.EntityId == created.Data.Id.ToString());
    }

    [Fact]
    public async Task Create_FractionalAmount_Rejected()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var result = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10.5m },
            "g6-test-user");

        Assert.False(result.Success);
        Assert.Contains("whole number", result.Message);
    }

    [Fact]
    public async Task Create_ZeroAmount_Rejected()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var result = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 0m },
            "g6-test-user");

        Assert.False(result.Success);
        Assert.Contains("greater than zero", result.Message);
    }

    [Fact]
    public async Task Create_AmountAboveGBound_Rejected()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var result = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 101m },
            "g6-test-user");

        Assert.False(result.Success);
        Assert.Contains("at most", result.Message);
    }

    [Fact]
    public async Task Create_OnCancelledLoan_Rejected()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var cancel = await _harness.Service.CancelAsync(
            loanId, "g6-test-user", "test");
        Assert.True(cancel.Success, cancel.Message);

        var result = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            "g6-test-user");

        Assert.False(result.Success);
        Assert.Contains("active loans", result.Message);
    }

    [Fact]
    public async Task Create_WithAnomaly_FailsClosed()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        await SeedOverCollectionAnomalyAsync(loanId, 1);

        var result = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            "g6-test-user");

        Assert.False(result.Success);
        Assert.Contains("anomaly", result.Message);
    }


    // =========================================================
    // AD-04 / AD-22 / AD-23 distribution examples
    // (canonical: 101/3 -> 33+33+35, 100.50/3 -> 33+33+34.50,
    //  2.00/4 -> 1+1, 2.50/4 -> 1+1+0.50)
    // =========================================================

    [Fact]
    public async Task Approve_Distribution_101_Over3_Example()
    {
        var employee = _harness.AddEmployee();

        // n = ceil(151/51) = 3 -> 51 + 51 + 49; e = 50;
        // G_after = 101 distributed over 3 pending rows.
        var loanId = await CreateLoanAsync(employee.Id, 151m, 51m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 50m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(50m, loan.EarlyPaidAmount);
        Assert.Equal(101m, loan.RemainingAmount);
        Assert.Equal(LoanStatus.Active, loan.Status);

        Assert.All(
            Originals(loan),
            x => Assert.Equal(LoanInstallmentStatus.Cancelled, x.Status));

        var shares = Replacements(loan).Select(x => x.Amount).ToList();
        Assert.Equal(new[] { 33m, 33m, 35m }, shares);
        Assert.All(
            Replacements(loan),
            x => Assert.Equal(LoanInstallmentStatus.Pending, x.Status));

        AssertFormI(loan);

        Assert.Contains(
            _harness.Audit.Calls,
            c =>
                c.Action == "Early Repay" &&
                c.EntityName == "EmployeeLoan" &&
                c.EntityId == loanId.ToString());
    }

    [Fact]
    public async Task Approve_Distribution_100_50_Over3_Example()
    {
        var employee = _harness.AddEmployee();

        // n = ceil(150.50/75) = 3 -> 75 + 75 + 0.50; e = 50;
        // G_after = 100.50 -> 33 + 33 + 34.50.
        var loanId = await CreateLoanAsync(employee.Id, 150.50m, 75m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 50m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(50m, loan.EarlyPaidAmount);
        Assert.Equal(100.50m, loan.RemainingAmount);

        var shares = Replacements(loan).Select(x => x.Amount).ToList();
        Assert.Equal(new[] { 33m, 33m, 34.50m }, shares);

        AssertFormI(loan);
    }

    [Fact]
    public async Task Approve_Distribution_2_00_Over4_Example()
    {
        var employee = _harness.AddEmployee();

        // n = ceil(6/1.5) = 4 -> 1.50 x 4; e = 4;
        // G_after = 2.00 -> n' = min(4, 2) = 2 -> 1 + 1.
        var loanId = await CreateLoanAsync(employee.Id, 6m, 1.5m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 4m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(4m, loan.EarlyPaidAmount);
        Assert.Equal(2m, loan.RemainingAmount);

        Assert.Equal(4, Originals(loan).Count);
        Assert.All(
            Originals(loan),
            x => Assert.Equal(LoanInstallmentStatus.Cancelled, x.Status));

        var replacements = Replacements(loan);
        Assert.Equal(2, replacements.Count);
        Assert.Equal(
            new[] { 1m, 1m },
            replacements.Select(x => x.Amount).ToArray());

        AssertFormI(loan);
    }

    [Fact]
    public async Task Approve_Distribution_2_50_Over4_Example()
    {
        var employee = _harness.AddEmployee();

        // n = ceil(6.50/2) = 4 -> 2 + 2 + 2 + 0.50; e = 4;
        // G_after = 2.50 -> n' = min(4, ceil(2.50)) = 3 and
        // baseShare = 0 -> AD-23 edge: 1 + 1 + 0.50.
        var loanId = await CreateLoanAsync(employee.Id, 6.50m, 2m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 4m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(4m, loan.EarlyPaidAmount);
        Assert.Equal(2.50m, loan.RemainingAmount);

        Assert.Equal(4, Originals(loan).Count);

        var replacements = Replacements(loan);
        Assert.Equal(3, replacements.Count);
        Assert.Equal(
            new[] { 1m, 1m, 0.50m },
            replacements.Select(x => x.Amount).ToArray());

        AssertFormI(loan);
    }


    // =========================================================
    // RT-12: partial early repayment - buckets reduced,
    // overdue (Applied) unchanged, reschedule produced, idempotent
    // =========================================================

    [Fact]
    public async Task Approve_PartialRT12_OverdueUnchangedRescheduleProduced()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        // Simulate payroll application of installment #1 without
        // collection (G_before drops from 100 to 75).
        await SeedAppliedAsync(loanId, 1);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 30m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);

        // Buckets: E = 30, P unchanged (0), R = 70.
        Assert.Equal(30m, loan.EarlyPaidAmount);
        Assert.Equal(0m, loan.PaidAmount);
        Assert.Equal(70m, loan.RemainingAmount);
        Assert.Equal(LoanStatus.Active, loan.Status);

        // Overdue (Applied) row unchanged: still Applied, same Amount,
        // still uncollected - never touched by Rule E.
        var applied = Originals(loan).Single(
            x => x.InstallmentNumber == 1);
        Assert.Equal(LoanInstallmentStatus.Applied, applied.Status);
        Assert.Equal(25m, applied.Amount);
        Assert.Equal(0m, applied.CollectedAmount);

        // Reschedule produced: G_after = 45 over 3 pending rows.
        Assert.Equal(
            new[] { 15m, 15m, 15m },
            Replacements(loan).Select(x => x.Amount).ToArray());
        Assert.All(
            Replacements(loan),
            x => Assert.Equal(LoanInstallmentStatus.Pending, x.Status));

        // All three pending originals (#2..#4) cancelled by the
        // cancel-and-replace; #1 (Applied) is untouched above.
        Assert.Equal(
            3,
            Originals(loan).Count(x =>
                x.Status == LoanInstallmentStatus.Cancelled));

        AssertFormI(loan);

        Assert.Contains(
            _harness.Audit.Calls,
            c =>
                c.Action == "Early Repay" &&
                c.EntityName == "EmployeeLoan" &&
                c.EntityId == loanId.ToString());
    }

    [Fact]
    public async Task Approve_SameRequestTwice_SecondFails()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);
        var requestId = created.Data!.Id;

        var first = await _harness.Service.ApproveEarlyRepaymentAsync(
            requestId, "g6-test-user");
        Assert.True(first.Success, first.Message);

        var second = await _harness.Service.ApproveEarlyRepaymentAsync(
            requestId, "g6-test-user");
        Assert.False(second.Success);
        Assert.Contains("already approved", second.Message);

        // Idempotent: money applied exactly once.
        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(10m, loan.EarlyPaidAmount);

        var request = await PersistedRequestAsync(requestId);
        Assert.Equal(EarlyRepaymentStatus.Approved, request.Status);
        Assert.Equal("g6-test-user", request.ApprovedByUserId);
    }

    [Fact]
    public async Task Approve_ConcurrentExactlyOneWins()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            TestUserId);
        Assert.True(created.Success, created.Message);
        var requestId = created.Data!.Id;

        await EnsureUserAsync("winner-a");
        await EnsureUserAsync("winner-b");

        using var other = _environment.CreateHarness();

        var first = _harness.Service.ApproveEarlyRepaymentAsync(
            requestId, "winner-a");
        var second = other.Service.ApproveEarlyRepaymentAsync(
            requestId, "winner-b");

        var results = await Task.WhenAll(first, second);

        // C-05: the atomic Pending -> Approved claim admits exactly
        // one approval; the loser observes 0 affected rows.
        Assert.Single(results, r => r.Success);
        Assert.Single(results, r => !r.Success);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(10m, loan.EarlyPaidAmount);

        var request = await PersistedRequestAsync(requestId);
        Assert.Equal(EarlyRepaymentStatus.Approved, request.Status);
        Assert.Contains(
            request.ApprovedByUserId!,
            new[] { "winner-a", "winner-b" });
    }


    // =========================================================
    // AD-07 / AD-16 full repayment
    // =========================================================

    [Fact]
    public async Task Approve_FullRepayment_PaidEarlyAndCompleted()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 100m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(100m, loan.EarlyPaidAmount);
        Assert.Equal(0m, loan.RemainingAmount);
        Assert.Equal(LoanStatus.Completed, loan.Status);

        // AD-07: pending rows settled through full early repayment are
        // PaidEarly (6), distinct from ordinary Cancelled; no
        // replacements are created (G_after = 0).
        Assert.Equal(4, loan.Installments.Count);
        Assert.All(
            loan.Installments,
            x => Assert.Equal(LoanInstallmentStatus.PaidEarly, x.Status));
        Assert.Empty(Replacements(loan));

        // Form I holds for Completed loans too: 0 == 100 - 100.
        AssertFormI(loan);
    }


    // =========================================================
    // AD-24 corner: G_after = 0 and R_after > 0
    // =========================================================

    [Fact]
    public async Task Approve_Ad24Corner_NeutralizesPendingKeepsApplied()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        await SeedAppliedAsync(loanId, 1);

        // G_before = 100 - 25 = 75; e = 75 drains the rescheduling
        // balance while 25 of applied principal stays outstanding.
        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 75m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var loan = await PersistedLoanAsync(loanId);

        Assert.Equal(75m, loan.EarlyPaidAmount);
        Assert.Equal(25m, loan.RemainingAmount);
        Assert.Equal(LoanStatus.Active, loan.Status);

        // Applied row preserved untouched.
        var applied = Originals(loan).Single(
            x => x.InstallmentNumber == 1);
        Assert.Equal(LoanInstallmentStatus.Applied, applied.Status);
        Assert.Equal(25m, applied.Amount);
        Assert.Equal(0m, applied.CollectedAmount);

        // Remaining pending rows neutralized to Cancelled - NOT
        // PaidEarly (that class is reserved for full repayment).
        Assert.Equal(4, loan.Installments.Count);
        Assert.Empty(Replacements(loan));
        Assert.Equal(
            3,
            Originals(loan).Count(x =>
                x.Status == LoanInstallmentStatus.Cancelled));

        AssertFormI(loan);
    }


    // =========================================================
    // AD-19: fail-closed at approval + claim rollback
    // =========================================================

    [Fact]
    public async Task Approve_WithAnomaly_FailsClosedRollsBackClaim()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);
        var requestId = created.Data!.Id;

        // Incompatible data introduced between creation and approval.
        await SeedOverCollectionAnomalyAsync(loanId, 2);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            requestId, "g6-test-user");

        Assert.False(approved.Success);
        Assert.Contains("anomaly", approved.Message);

        // The claim ran inside the transaction and must have been
        // rolled back with the failure: request still Pending, no
        // money moved.
        var request = await PersistedRequestAsync(requestId);
        Assert.Equal(EarlyRepaymentStatus.Pending, request.Status);
        Assert.Null(request.ApprovedByUserId);
        Assert.Null(request.ApprovedAt);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(0m, loan.EarlyPaidAmount);
        Assert.Equal(100m, loan.RemainingAmount);
    }


    // =========================================================
    // RT-17 / AD-18: multi-cycle resume never double-replaces
    // =========================================================

    [Fact]
    public async Task Resume_MultiCycle_NoDoubleReplacement_RT17()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        // ---- Cycle 1: suspend, generation skips all four rows,
        //      resume replaces each skipped row once. ----
        var suspend1 = await _harness.Service.SuspendAsync(
            loanId, "g6-test-user", "cycle 1");
        Assert.True(suspend1.Success, suspend1.Message);

        await SetPendingToSkippedAsync(loanId);

        var resume1 = await _harness.Service.ResumeAsync(loanId);
        Assert.True(resume1.Success, resume1.Message);

        var after1 = await PersistedLoanAsync(loanId);
        Assert.Equal(LoanStatus.Active, after1.Status);

        var originals1 = Originals(after1);
        Assert.Equal(4, originals1.Count);
        Assert.All(
            originals1,
            x => Assert.Equal(LoanInstallmentStatus.Skipped, x.Status));

        var successors1 = Replacements(after1);
        Assert.Equal(4, successors1.Count);
        foreach (var original in originals1)
        {
            Assert.Equal(
                1,
                successors1.Count(s =>
                    s.RescheduledFromInstallmentId == original.Id));
        }

        AssertFormI(after1);

        // ---- Cycle 2: suspend again, the first-generation
        //      replacements are skipped, resume must replace only
        //      rows that do not already have a successor (AD-18). ----
        var suspend2 = await _harness.Service.SuspendAsync(
            loanId, "g6-test-user", "cycle 2");
        Assert.True(suspend2.Success, suspend2.Message);

        await SetPendingToSkippedAsync(loanId);

        var resume2 = await _harness.Service.ResumeAsync(loanId);
        Assert.True(resume2.Success, resume2.Message);

        var after2 = await PersistedLoanAsync(loanId);
        Assert.Equal(LoanStatus.Active, after2.Status);

        // Original rows: still exactly one successor each - a second
        // cycle must never attach another replacement to them.
        var originals2 = Originals(after2);
        Assert.Equal(4, originals2.Count);
        var allSuccessors2 = Replacements(after2);
        foreach (var original in originals2)
        {
            Assert.Equal(
                1,
                allSuccessors2.Count(s =>
                    s.RescheduledFromInstallmentId == original.Id));
        }

        // First-generation successors: exactly one successor each.
        var generation1 = allSuccessors2
            .Where(s => originals2.Any(o => o.Id == s.RescheduledFromInstallmentId))
            .ToList();
        Assert.Equal(4, generation1.Count);
        foreach (var row in generation1)
        {
            Assert.Equal(
                1,
                allSuccessors2.Count(s =>
                    s.RescheduledFromInstallmentId == row.Id));
        }

        // 4 originals + 4 first-generation + 4 second-generation.
        Assert.Equal(12, after2.Installments.Count);

        AssertFormI(after2);
    }


    // =========================================================
    // AD-17: cancellation blocked while early-repaid principal exists
    // =========================================================

    [Fact]
    public async Task Cancel_AfterEarlyRepayment_Blocked_AD17()
    {
        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var created = await _harness.Service.CreateEarlyRepaymentAsync(
            loanId,
            new CreateEarlyRepaymentDto { Amount = 10m },
            "g6-test-user");
        Assert.True(created.Success, created.Message);

        var approved = await _harness.Service.ApproveEarlyRepaymentAsync(
            created.Data!.Id, "g6-test-user");
        Assert.True(approved.Success, approved.Message);

        var cancel = await _harness.Service.CancelAsync(
            loanId, "g6-test-user", "should be blocked");

        Assert.False(cancel.Success);
        Assert.Contains("early repayment amounts", cancel.Message);

        var loan = await PersistedLoanAsync(loanId);
        Assert.Equal(LoanStatus.Active, loan.Status);
        Assert.Equal(10m, loan.EarlyPaidAmount);
    }


    // =========================================================
    // RT-2: PaidInstallments is derived, never a stored counter
    // =========================================================

    [Fact]
    public async Task PaidInstallments_IsDerivedNotMapped()
    {
        var entityType = _harness.Context.Model
            .FindEntityType(typeof(EmployeeLoan));

        Assert.NotNull(entityType);
        Assert.Null(
            entityType!.FindProperty(nameof(EmployeeLoan.PaidInstallments)));
        Assert.NotNull(
            entityType.FindProperty(nameof(EmployeeLoan.NumberOfInstallments)));

        var employee = _harness.AddEmployee();
        var loanId = await CreateLoanAsync(employee.Id, 100m, 25m);

        var loan = await _harness.Context.EmployeeLoans
            .Include(x => x.Installments)
            .FirstAsync(x => x.Id == loanId);

        foreach (var number in new[] { 1, 2 })
        {
            var row = loan.Installments.First(
                x => x.InstallmentNumber == number);
            row.Status = LoanInstallmentStatus.Paid;
            row.CollectedAmount = row.Amount;
            row.PaidAt = DateTime.UtcNow;
        }

        await _harness.Context.SaveChangesAsync();

        var persisted = await PersistedLoanAsync(loanId);
        Assert.Equal(2, persisted.PaidInstallments);
        Assert.Equal(
            persisted.Installments.Count(x =>
                x.Status == LoanInstallmentStatus.Paid),
            persisted.PaidInstallments);
    }


    // =========================================================
    // Permission contract (Step 6): constant, dynamic policy,
    // definition-provider seed
    // =========================================================

    [Fact]
    public async Task Permission_PayrollLoanApprove_PolicyAndDefinition()
    {
        Assert.Equal(
            "HR.PayrollLoan.Approve",
            HRPermissions.PayrollLoan.Approve);

        // PermissionPolicyProvider resolves any permission-named
        // policy through the PermissionRequirement fallback - no
        // explicit AddPolicy registration is required.
        var policyProvider = new PermissionPolicyProvider(
            Options.Create(new AuthorizationOptions()));

        var policy = await policyProvider.GetPolicyAsync(
            HRPermissions.PayrollLoan.Approve);

        Assert.NotNull(policy);
        Assert.Contains(
            policy!.Requirements,
            r =>
                r is PermissionRequirement requirement &&
                requirement.Permission == HRPermissions.PayrollLoan.Approve);

        // HRDefinitionProvider seeds the permission for assignment.
        var permissions = new HRDefinitionProvider()
            .GetPermissions()
            .ToList();

        var approve = Assert.Single(
            permissions,
            p => p.Key == HRPermissions.PayrollLoan.Approve);

        Assert.Equal("PayrollLoan", approve.GroupKey);
        Assert.Equal("Approve Payroll Loan", approve.Name);
        Assert.Equal(
            "Allows approving early repayment requests.",
            approve.Description);
    }
}
