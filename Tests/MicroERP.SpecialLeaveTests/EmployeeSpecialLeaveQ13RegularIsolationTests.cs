using MicroERP.Application.Features.Leaves.EmployeeLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaves.Services;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Q13 type isolation (Agent 4): the regular leave endpoint accepts ONLY
/// {Annual, Sick, Emergency, Unpaid}; special types (5–9) and Unknown are
/// rejected on create and on UpdateAsync type assignment, while an allowed
/// type still flows through the full regular create path.
/// </summary>
public sealed class EmployeeSpecialLeaveQ13RegularIsolationTests
{
    private static DateOnly PeriodStart =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    private static EmployeeLeaveService BuildService(
        SpecialLeaveTestHarness harness)
    {
        return new EmployeeLeaveService(
            harness.Context,
            new StubEmployeeLeaveQueries(harness.Context),
            new StubLeaveBalanceGenerator(),
            new StubFileStorageService(),
            new RecordingAuditService(),
            new StubNotificationService(),
            new StubNotificationRecipientResolver());
    }

    private static CreateLeaveDto NewRegularDto(LeaveType type) =>
        new()
        {
            LeaveType = type,
            StartDate = PeriodStart,
            EndDate = PeriodStart.AddDays(4),
            Reason = "regular leave request"
        };

    [Fact]
    public async Task Create_WithSpecialType_ReturnsIsolationFailure_NoRowWritten()
    {
        using var harness = new SpecialLeaveTestHarness();
        var service = BuildService(harness);
        var employeeId = harness.SeedEmployee();
        var userId = harness.Context.Employees.Single().UserId;

        var result = await service.CreateAsync(
            userId,
            NewRegularDto(LeaveType.Marriage));

        Assert.False(result.Success);
        Assert.Equal(
            $"Leave type {LeaveType.Marriage} is a special leave type " +
            "and cannot be used through the regular leave endpoint.",
            result.Message);
        Assert.Equal(0, harness.Context.EmployeeLeaves.Count());
        Assert.Equal(employeeId, harness.Context.Employees.Single().Id);
    }

    [Fact]
    public async Task Create_WithUnknownType_ReturnsIsolationFailure_NoRowWritten()
    {
        using var harness = new SpecialLeaveTestHarness();
        var service = BuildService(harness);
        harness.SeedEmployee();
        var userId = harness.Context.Employees.Single().UserId;

        var result = await service.CreateAsync(
            userId,
            NewRegularDto(LeaveType.Unknown));

        Assert.False(result.Success);
        Assert.Contains(
            "is a special leave type",
            result.Message);
        Assert.Equal(0, harness.Context.EmployeeLeaves.Count());
    }

    [Fact]
    public async Task Create_WithAllowedRegularType_Succeeds_PendingRowWritten()
    {
        using var harness = new SpecialLeaveTestHarness();
        var service = BuildService(harness);
        harness.SeedEmployee();
        var userId = harness.Context.Employees.Single().UserId;

        var result = await service.CreateAsync(
            userId,
            NewRegularDto(LeaveType.Unpaid));

        Assert.True(result.Success, result.Message);

        var leave = harness.Context.EmployeeLeaves.Single();
        Assert.Equal(LeaveType.Unpaid, leave.LeaveType);
        Assert.Equal(LeaveStatus.Pending, leave.Status);
        Assert.True(leave.TotalDays > 0);
    }

    [Fact]
    public async Task Update_TypeChangeToSpecialType_IsRejected_TypeUnchanged()
    {
        using var harness = new SpecialLeaveTestHarness();
        var service = BuildService(harness);
        harness.SeedEmployee();
        var userId = harness.Context.Employees.Single().UserId;

        var create = await service.CreateAsync(
            userId,
            NewRegularDto(LeaveType.Unpaid));
        Assert.True(create.Success, create.Message);

        var leaveId = harness.Context.EmployeeLeaves.Single().Id;

        var update = await service.UpdateAsync(
            leaveId,
            new UpdateLeaveDto { LeaveType = LeaveType.Maternity });

        Assert.False(update.Success);
        Assert.Equal(
            $"Leave type {LeaveType.Maternity} is a special leave type " +
            "and cannot be used through the regular leave endpoint.",
            update.Message);

        var leave = harness.Context.EmployeeLeaves.Single();
        Assert.Equal(LeaveType.Unpaid, leave.LeaveType);
    }

    [Fact]
    public async Task Update_TypeChangeWithinRegularAllowlist_IsAccepted()
    {
        using var harness = new SpecialLeaveTestHarness();
        var service = BuildService(harness);
        harness.SeedEmployee();
        var userId = harness.Context.Employees.Single().UserId;

        var create = await service.CreateAsync(
            userId,
            NewRegularDto(LeaveType.Unpaid));
        Assert.True(create.Success, create.Message);

        var leaveId = harness.Context.EmployeeLeaves.Single().Id;

        var update = await service.UpdateAsync(
            leaveId,
            new UpdateLeaveDto { LeaveType = LeaveType.Annual });

        Assert.True(update.Success, update.Message);
        Assert.Equal(
            LeaveType.Annual,
            harness.Context.EmployeeLeaves.Single().LeaveType);
    }
}
