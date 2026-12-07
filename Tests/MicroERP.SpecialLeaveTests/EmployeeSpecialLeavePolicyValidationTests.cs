using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Q8 (Agent 4): MaximumDaysPerRequest = 0 means NO Special Leave request
/// may be created (NOT unlimited); backend validation is authoritative on
/// create AND on the permitted StartDate edit (D4).
/// </summary>
public sealed class EmployeeSpecialLeavePolicyValidationTests
{
    private const string PolicyDisabledMessage =
        "Special leave requests are not allowed by the leave policy for this type.";

    private const string CapExceededMessage =
        "Leave duration exceeds the policy maximum allowed days per request.";

    private static DateOnly FutureStart =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

    private static void SetPerRequestCap(
        SpecialLeaveTestHarness harness,
        LeaveType leaveType,
        int cap)
    {
        var policy = harness.Context.LeavePolicies
            .Single(x => x.LeaveType == leaveType);

        policy.MaximumDaysPerRequest = cap;
        harness.Context.SaveChanges();
    }

    [Fact]
    public async Task Create_WhenMaximumDaysPerRequestIsZero_ReturnsPolicyDisabledFailure_NoRowWritten()
    {
        using var harness = new SpecialLeaveTestHarness();
        var employeeId = harness.SeedEmployee();

        // Explicit 0 — the shipped production state (fail-closed per Q8).
        SetPerRequestCap(harness, LeaveType.BereavementFirstDegree, 0);

        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));

        Assert.False(result.Success);
        Assert.Equal(PolicyDisabledMessage, result.Message);
        Assert.Equal(0, harness.Context.EmployeeSpecialLeaves.Count());
    }

    [Fact]
    public async Task Create_WhenPerRequestCapPositive_Succeeds_AndDurationComesFromPerRequestCap()
    {
        using var harness = new SpecialLeaveTestHarness();
        var employeeId = harness.SeedEmployee();

        // Annual stays 7; per-request cap is 3 — duration must follow the
        // per-request cap (D4), not the annual field.
        SetPerRequestCap(harness, LeaveType.BereavementFirstDegree, 3);

        var start = FutureStart;
        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(SpecialLeaveType.BereavementFirstDegree, start));

        Assert.True(result.Success, result.Message);

        var leave = harness.Context.EmployeeSpecialLeaves.Single();
        Assert.Equal(3, leave.TotalDays);
        Assert.Equal(start.AddDays(2), leave.EndDate);
    }

    [Fact]
    public async Task Edit_WhenPolicyCapSetToZeroAfterCreate_IsRejected_LeaveUntouched()
    {
        using var harness = new SpecialLeaveTestHarness();
        var employeeId = harness.SeedEmployee();

        var start = FutureStart;
        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(SpecialLeaveType.BereavementFirstDegree, start));
        Assert.True(create.Success, create.Message);

        // Policy lowered to 0 AFTER the create — the edit must be blocked
        // (D4: validate after permitted StartDate edit).
        SetPerRequestCap(harness, LeaveType.BereavementFirstDegree, 0);

        var update = await harness.Service.UpdateAsync(
            create.Data!.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = start.AddDays(10) });

        Assert.False(update.Success);
        Assert.Equal(PolicyDisabledMessage, update.Message);

        var leave = harness.Context.EmployeeSpecialLeaves.Single();
        Assert.Equal(start, leave.StartDate);
    }

    [Fact]
    public async Task Edit_WhenTotalDaysExceedsLoweredCap_IsRejected_LeaveUntouched()
    {
        using var harness = new SpecialLeaveTestHarness();
        var employeeId = harness.SeedEmployee();

        var start = FutureStart;
        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(SpecialLeaveType.BereavementFirstDegree, start));
        Assert.True(create.Success, create.Message);
        Assert.Equal(7, harness.Context.EmployeeSpecialLeaves.Single().TotalDays);

        // Cap lowered below the already-granted duration (7 > 3).
        SetPerRequestCap(harness, LeaveType.BereavementFirstDegree, 3);

        var update = await harness.Service.UpdateAsync(
            create.Data!.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = start.AddDays(10) });

        Assert.False(update.Success);
        Assert.Equal(CapExceededMessage, update.Message);

        var leave = harness.Context.EmployeeSpecialLeaves.Single();
        Assert.Equal(start, leave.StartDate);
    }
}
