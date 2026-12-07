using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Window 4 / D4: reject any StartDate in the past in BOTH operations
/// (CreateAsync and UpdateAsync), using the Q9 UTC date-only clock.
/// Boundary ruling: "past" is strictly before today — creating a leave
/// that starts TODAY remains valid (it becomes uneditable immediately
/// under Q11's inclusive started-guard). UpdateAsync keeps its stricter
/// Q11 rule (new StartDate must be strictly in the future).
/// </summary>
public sealed class EmployeeSpecialLeaveD4PastStartValidationTests : IDisposable
{
    private static DateOnly Today =>
        DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly SpecialLeaveTestHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task Create_PastStartDate_IsRejected_NothingWritten()
    {
        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true);

        var employeeId = harness.SeedEmployee();

        harness.SeedBalance(
            employeeId,
            LeaveType.Annual,
            Today.Year,
            usedDays: 2);

        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(-1)));

        Assert.False(result.Success);
        Assert.Equal(
            "The start date cannot be in the past.",
            result.Message);

        // Fail-closed: the rejection happens inside the transaction, after
        // the idempotency replay (Q7 Option B) and before any mutation —
        // begun, never committed, rolled back on dispose.
        Assert.Equal(1, harness.TransactionCounter!.Begun);
        Assert.Equal(0, harness.TransactionCounter!.Committed);
        Assert.Equal(1, harness.TransactionCounter!.RolledBack);

        Assert.Equal(0, harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(
            0,
            harness.Context.EmployeeSpecialLeaveOperationSnapshots.Count());
        Assert.Equal(
            2,
            harness.GetBalance(
                employeeId, LeaveType.Annual, Today.Year).UsedDays);
    }

    [Fact]
    public async Task Create_TodayStartDate_IsAccepted_PastIsStrict()
    {
        var employeeId = _harness.SeedEmployee();

        var result = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today));

        // D4 boundary: today itself is NOT in the past.
        Assert.True(result.Success, result.Message);

        var leave = _harness.Context.EmployeeSpecialLeaves
            .Single(x => x.Id == result.Data!.Id);
        Assert.Equal(Today, leave.StartDate);
        Assert.Equal(Today.AddDays(6), leave.EndDate);
    }

    [Fact]
    public async Task Update_PastStartDate_IsRejected_StateUntouched()
    {
        var employeeId = _harness.SeedEmployee();

        var create = await _harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            _harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                Today.AddDays(10)));

        Assert.True(create.Success, create.Message);
        var leaveId = create.Data!.Id;

        var result = await _harness.Service.UpdateAsync(
            leaveId,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = Today.AddDays(-3) });

        // D4 update half: consistent with the create-side convention (and
        // with Q11's stricter "must be in the future" rule, which also
        // covers an edit to today).
        Assert.False(result.Success);
        Assert.Equal(
            "The new start date must be in the future.",
            result.Message);

        var untouched = _harness.Context.EmployeeSpecialLeaves
            .AsNoTracking()
            .Single(x => x.Id == leaveId);
        Assert.Equal(Today.AddDays(10), untouched.StartDate);
        Assert.Equal(Today.AddDays(16), untouched.EndDate);
        Assert.Equal(7, untouched.TotalDays);
    }
}
