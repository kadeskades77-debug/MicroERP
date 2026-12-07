using System.Reflection;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.CarryForwardTests;

public sealed class LeaveCarryForwardServiceTests
{
    // =========================================================
    // Helpers
    // =========================================================

    private static DateOnly PastDate() =>
        CarryForwardTestHarness.Today.AddDays(-1);

    private static DateOnly FutureDate() =>
        CarryForwardTestHarness.Today.AddDays(30);


    // =========================================================
    // Approve: success paths
    // =========================================================

    [Fact]
    public async Task Approve_PartialDays_ApprovesReducedAmount()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-partial");
        var row = h.SeedRow(employeeId, eligibleDays: 10);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = 6 },
            "hr-user");

        Assert.True(result.Success, result.Message);
        Assert.Equal(6, result.Data!.ApprovedDays);
        Assert.Equal((int)CarryForwardStatus.Approved, result.Data.StatusId);
        Assert.Equal("Approved", result.Data.Status);
        Assert.Equal("hr-user", result.Data.ApprovedByUserId);
        Assert.NotNull(result.Data.ApprovedOn);

        var stored = h.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Approved, stored.Status);
        Assert.Equal(6, stored.ApprovedDays);
    }

    [Fact]
    public async Task Approve_NullApprovedDays_ApprovesFullEligible()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-full");
        var row = h.SeedRow(employeeId, eligibleDays: 10);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = null },
            "hr-user");

        Assert.True(result.Success, result.Message);
        Assert.Equal(10, result.Data!.ApprovedDays);

        var stored = h.Reload(row.Id);
        Assert.Equal(10, stored.ApprovedDays);
    }

    [Fact]
    public async Task Approve_Succeeds_RecordsAuditEntry()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-audit");
        var row = h.SeedRow(employeeId);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = 4 },
            "hr-user");

        Assert.True(result.Success, result.Message);
        Assert.Contains(
            h.AuditService.Entries,
            x =>
                x.Action == AuditActions.Approve &&
                x.EntityName == nameof(
                    MicroERP.Domin.Entities.EmployeeLeaves
                        .EmployeeLeaveCarryForward) &&
                x.EntityId == row.Id.ToString());
    }


    // =========================================================
    // Approve: rejection paths
    // =========================================================

    [Fact]
    public async Task Approve_ExceedingEligible_Fails_AndKeepsPending()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-over");
        var row = h.SeedRow(employeeId, eligibleDays: 10);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = 11 },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Approved days cannot exceed eligible days",
            result.Message);

        var stored = h.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Pending, stored.Status);
        Assert.Null(stored.ApprovedDays);
    }

    [Fact]
    public async Task Approve_ZeroDays_Fails_AndKeepsPending()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-zero");
        var row = h.SeedRow(employeeId);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = 0 },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(row.Id).Status);
    }

    [Fact]
    public async Task Approve_NegativeDays_Fails_AndKeepsPending()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-neg");
        var row = h.SeedRow(employeeId);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto { ApprovedDays = -5 },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(row.Id).Status);
    }

    [Fact]
    public async Task Approve_AfterValidTo_Fails()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("approve-lapsed");
        var row = h.SeedRow(employeeId, validTo: PastDate());

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto(),
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Carry-forward period has expired",
            result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(row.Id).Status);
    }

    [Theory]
    [InlineData(CarryForwardStatus.Approved)]
    [InlineData(CarryForwardStatus.Rejected)]
    [InlineData(CarryForwardStatus.Expired)]
    public async Task Approve_NonPending_Fails(
        CarryForwardStatus status)
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee($"approve-status-{status}");
        var row = h.SeedRow(employeeId, status: status);

        var result = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto(),
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Only pending carry-forwards can be approved",
            result.Message);
        Assert.Equal(status, h.Reload(row.Id).Status);
    }

    [Fact]
    public async Task Approve_NotFound_Fails()
    {
        using var h = new CarryForwardTestHarness();

        var result = await h.Service.ApproveAsync(
            999999,
            new ApproveCarryForwardDto(),
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains("Carry-forward not found", result.Message);
    }


    // =========================================================
    // Reject
    // =========================================================

    [Fact]
    public async Task Reject_SetsReasonAndRejectionFields()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("reject-ok");
        var row = h.SeedRow(employeeId);

        var result = await h.Service.RejectAsync(
            row.Id,
            new RejectCarryForwardDto
            {
                RejectionReason = "Insufficient remaining balance"
            },
            "hr-user");

        Assert.True(result.Success, result.Message);
        Assert.Equal(
            (int)CarryForwardStatus.Rejected,
            result.Data!.StatusId);
        Assert.Equal(
            "Insufficient remaining balance",
            result.Data.RejectionReason);
        Assert.Equal("hr-user", result.Data.RejectedByUserId);
        Assert.NotNull(result.Data.RejectedOn);

        var stored = h.Reload(row.Id);
        Assert.Equal(CarryForwardStatus.Rejected, stored.Status);
        Assert.Equal(
            "Insufficient remaining balance",
            stored.RejectionReason);

        Assert.Contains(
            h.AuditService.Entries,
            x =>
                x.Action == AuditActions.Reject &&
                x.EntityId == row.Id.ToString());
    }

    [Fact]
    public async Task Reject_EmptyReason_Fails_AndKeepsPending()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("reject-empty");
        var row = h.SeedRow(employeeId);

        var result = await h.Service.RejectAsync(
            row.Id,
            new RejectCarryForwardDto { RejectionReason = "" },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains("Rejection reason is required", result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(row.Id).Status);
    }

    [Fact]
    public async Task Reject_AfterValidTo_Fails()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("reject-lapsed");
        var row = h.SeedRow(employeeId, validTo: PastDate());

        var result = await h.Service.RejectAsync(
            row.Id,
            new RejectCarryForwardDto { RejectionReason = "late" },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Carry-forward period has expired",
            result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(row.Id).Status);
    }

    [Theory]
    [InlineData(CarryForwardStatus.Approved)]
    [InlineData(CarryForwardStatus.Rejected)]
    public async Task Reject_NonPending_Fails(CarryForwardStatus status)
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee($"reject-status-{status}");
        var row = h.SeedRow(employeeId, status: status);

        var result = await h.Service.RejectAsync(
            row.Id,
            new RejectCarryForwardDto { RejectionReason = "late" },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Only pending carry-forwards can be rejected",
            result.Message);
        Assert.Equal(status, h.Reload(row.Id).Status);
    }


    // =========================================================
    // Bulk approve
    // =========================================================

    [Fact]
    public async Task Bulk_EmptyItems_Fails()
    {
        using var h = new CarryForwardTestHarness();

        var result = await h.Service.BulkApproveAsync(
            new BulkApproveCarryForwardDto
            {
                Items = Array.Empty<ApproveCarryForwardItemDto>()
            },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "Carry-forward items are required",
            result.Message);
    }

    [Fact]
    public async Task Bulk_OneInvalidItem_AllOrNothing_NothingApproved()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("bulk-atomic");
        var good = h.SeedRow(employeeId, sourceYear: 2024, eligibleDays: 10);
        var bad = h.SeedRow(employeeId, sourceYear: 2025, eligibleDays: 5);

        // Valid first, invalid second — validation must run for ALL
        // items before ANY mutation, so even on InMemory (where rollback
        // is a no-op) nothing is approved.
        var result = await h.Service.BulkApproveAsync(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto
                    {
                        Id = good.Id,
                        ApprovedDays = 5
                    },
                    new ApproveCarryForwardItemDto
                    {
                        Id = bad.Id,
                        ApprovedDays = 99
                    }
                }
            },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains(
            "approved days cannot exceed eligible days",
            result.Message);

        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(good.Id).Status);
        Assert.Null(h.Reload(good.Id).ApprovedDays);

        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(bad.Id).Status);
        Assert.Null(h.Reload(bad.Id).ApprovedDays);

        Assert.Empty(h.AuditService.Entries);
    }

    [Fact]
    public async Task Bulk_OneExpiredItem_AllOrNothing_NothingApproved()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("bulk-expired");
        var valid = h.SeedRow(employeeId, sourceYear: 2024);
        var lapsed = h.SeedRow(
            employeeId,
            sourceYear: 2025,
            validTo: PastDate());

        var result = await h.Service.BulkApproveAsync(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto { Id = valid.Id },
                    new ApproveCarryForwardItemDto { Id = lapsed.Id }
                }
            },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains("period has expired", result.Message);

        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(valid.Id).Status);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(lapsed.Id).Status);
    }

    [Fact]
    public async Task Bulk_MissingItem_Fails_BeforeAnyMutation()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("bulk-missing");
        var present = h.SeedRow(employeeId, sourceYear: 2024);

        var result = await h.Service.BulkApproveAsync(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto { Id = present.Id },
                    new ApproveCarryForwardItemDto { Id = 999999 }
                }
            },
            "hr-user");

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(present.Id).Status);
    }

    [Fact]
    public async Task Bulk_ValidItems_AllApproved_ReturnsRequestOrder()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("bulk-ok");
        var first = h.SeedRow(employeeId, sourceYear: 2024, eligibleDays: 10);
        var second = h.SeedRow(employeeId, sourceYear: 2025, eligibleDays: 8);

        var result = await h.Service.BulkApproveAsync(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto
                    {
                        Id = second.Id,
                        ApprovedDays = 5
                    },
                    new ApproveCarryForwardItemDto { Id = first.Id }
                }
            },
            "hr-user");

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Data!.Count);

        // Response mirrors the REQUEST order, not query order.
        Assert.Equal(second.Id, result.Data[0].Id);
        Assert.Equal(first.Id, result.Data[1].Id);

        Assert.All(result.Data, x =>
            Assert.Equal((int)CarryForwardStatus.Approved, x.StatusId));

        Assert.Equal(5, result.Data[0].ApprovedDays);
        Assert.Equal(10, result.Data[1].ApprovedDays);

        Assert.Equal(
            CarryForwardStatus.Approved,
            h.Reload(first.Id).Status);
        Assert.Equal(
            CarryForwardStatus.Approved,
            h.Reload(second.Id).Status);

        Assert.Equal(2, h.AuditService.Entries.Count);
        Assert.All(
            h.AuditService.Entries,
            x => Assert.Equal(AuditActions.Approve, x.Action));
    }


    // =========================================================
    // Contract surface: no cancel operation exists
    // =========================================================

    [Fact]
    public void Service_Surface_HasNoCancelOperation()
    {
        var names = typeof(ILeaveCarryForwardService)
            .GetMethods()
            .Select(x => x.Name)
            .Concat(
                typeof(LeaveCarryForwardService)
                    .GetMethods(
                        BindingFlags.Public |
                        BindingFlags.Instance |
                        BindingFlags.DeclaredOnly)
                    .Select(x => x.Name))
            .ToList();

        Assert.DoesNotContain(
            names,
            x => x.Contains("Cancel", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            new[]
            {
                nameof(ILeaveCarryForwardService.ApproveAsync),
                nameof(ILeaveCarryForwardService.BulkApproveAsync),
                nameof(ILeaveCarryForwardService.GetAllAsync),
                nameof(ILeaveCarryForwardService.GetByIdAsync),
                nameof(ILeaveCarryForwardService.RejectAsync)
            },
            typeof(ILeaveCarryForwardService)
                .GetMethods()
                .Select(x => x.Name)
                .OrderBy(x => x, StringComparer.Ordinal));
    }


    // =========================================================
    // Read model: lapsed pending rows hidden from pending list
    // =========================================================

    [Fact]
    public async Task GetAll_PendingList_HidesLapsedPendingRows()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("list-filter");

        var pendingValid = h.SeedRow(
            employeeId,
            sourceYear: 2024,
            validTo: FutureDate());

        var pendingLapsed = h.SeedRow(
            employeeId,
            sourceYear: 2025,
            validTo: PastDate());

        var approvedLapsed = h.SeedRow(
            employeeId,
            sourceYear: 2026,
            status: CarryForwardStatus.Approved,
            validTo: PastDate());

        var all = await h.Service.GetAllAsync(null, null, employeeId);
        Assert.True(all.Success, all.Message);
        Assert.Equal(3, all.Data!.Count);

        var pending = await h.Service.GetAllAsync(
            (int)CarryForwardStatus.Pending,
            null,
            employeeId);

        Assert.True(pending.Success, pending.Message);
        var pendingRows = pending.Data!;
        Assert.Single(pendingRows);
        Assert.Equal(pendingValid.Id, pendingRows[0].Id);

        // Read-time filter only: the lapsed pending row is untouched in
        // the store (expiry mutation is Agent 2's maintenance job).
        Assert.Equal(
            CarryForwardStatus.Pending,
            h.Reload(pendingLapsed.Id).Status);

        var approved = await h.Service.GetAllAsync(
            (int)CarryForwardStatus.Approved,
            null,
            employeeId);
        Assert.True(approved.Success, approved.Message);
        var approvedRows = approved.Data!;
        Assert.Single(approvedRows);
        Assert.Equal(approvedLapsed.Id, approvedRows[0].Id);

        var byYear = await h.Service.GetAllAsync(null, 2025, employeeId);
        Assert.True(byYear.Success, byYear.Message);
        Assert.Single(byYear.Data!);
        Assert.Equal(pendingLapsed.Id, byYear.Data![0].Id);
    }

    [Fact]
    public async Task GetById_NotFound_Fails()
    {
        using var h = new CarryForwardTestHarness();

        var result = await h.Service.GetByIdAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("Carry-forward not found", result.Message);
    }


    // =========================================================
    // DTO shape
    // =========================================================

    [Fact]
    public async Task Dto_Shape_MapsStatusTargetYearAndRemainingDays()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("dto-shape");
        var row = h.SeedRow(
            employeeId,
            sourceYear: 2025,
            eligibleDays: 10,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: CarryForwardTestHarness.Today.AddDays(45));

        var approved = await h.Service.ApproveAsync(
            row.Id,
            new ApproveCarryForwardDto(),
            "hr-user");

        Assert.True(approved.Success, approved.Message);

        // Simulate Agent 2's future consumption/expiry counters.
        var tracked = h.Context.EmployeeLeaveCarryForwards
            .Single(x => x.Id == row.Id);
        tracked.ConsumedDays = 4;
        tracked.ExpiredDays = 2;
        h.Context.SaveChanges();

        var fetched = await h.Service.GetByIdAsync(row.Id);
        Assert.True(fetched.Success, fetched.Message);

        var dto = fetched.Data!;
        Assert.Equal(row.Id, dto.Id);
        Assert.Equal(employeeId, dto.EmployeeId);
        Assert.Equal("Employee dto-shape", dto.EmployeeName);
        Assert.Equal((int)LeaveType.Annual, dto.LeaveTypeId);
        Assert.Equal(nameof(LeaveType.Annual), dto.LeaveType);
        Assert.Equal(2025, dto.SourceYear);
        Assert.Equal(2026, dto.TargetYear);
        Assert.Equal(10, dto.EligibleDays);
        Assert.Equal((int)CarryForwardStatus.Approved, dto.StatusId);
        Assert.Equal("Approved", dto.Status);
        Assert.Equal(10, dto.ApprovedDays);
        Assert.Equal(4, dto.ConsumedDays);
        Assert.Equal(2, dto.ExpiredDays);
        Assert.Equal(4, dto.RemainingDays);
        Assert.False(dto.IsExpired);
        Assert.Equal("hr-user", dto.ApprovedByUserId);
        Assert.NotNull(dto.ApprovedOn);
        Assert.Null(dto.RejectionReason);
    }

    [Fact]
    public async Task Dto_Shape_LapsedRow_ReportsIsExpired()
    {
        using var h = new CarryForwardTestHarness();
        var employeeId = h.SeedEmployee("dto-expired");
        var row = h.SeedRow(
            employeeId,
            validFrom: new DateOnly(2025, 1, 1),
            validTo: PastDate());

        var fetched = await h.Service.GetByIdAsync(row.Id);

        Assert.True(fetched.Success, fetched.Message);
        Assert.True(fetched.Data!.IsExpired);
        Assert.Equal(2025, fetched.Data.TargetYear);
        Assert.Equal(0, fetched.Data.RemainingDays);
    }
}
