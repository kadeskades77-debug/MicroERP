using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Q5 audit/notification independence half (Agent 4): a successful core
/// database operation must NOT roll back because Audit or Notification
/// processing failed; failures are recorded independently (structured
/// LogError) — silent loss is unacceptable, and audit runs strictly AFTER
/// commit (never inside the transaction).
/// </summary>
public sealed class EmployeeSpecialLeaveQ5AuditNotificationTests
{
    private static DateOnly FutureStart =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);

    [Fact]
    public async Task Create_WhenAuditThrows_OperationStillCommitted_AndFailureRecorded()
    {
        var audit = new RecordingAuditService
        {
            ThrowOnLog = new InvalidOperationException(
                "audit backend unavailable")
        };

        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            auditService: audit);

        var logger = (RecordingLogger<EmployeeSpecialLeaveService>)
            harness.Logger;

        var employeeId = harness.SeedEmployee();

        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));

        // Core operation succeeded and stayed committed (Q5 Option B).
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(1, harness.TransactionCounter!.Committed);
        Assert.Equal(0, harness.TransactionCounter!.RolledBack);

        // Failure recorded independently — not silent, not transactional.
        Assert.Single(logger.Errors);
        Assert.Contains(
            "audit",
            logger.Errors[0].Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(logger.Errors[0].Exception);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Create_WhenNotificationThrows_OperationStillCommitted_AndFailureRecorded()
    {
        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            notificationService: new ThrowingNotificationService());

        var logger = (RecordingLogger<EmployeeSpecialLeaveService>)
            harness.Logger;

        var employeeId = harness.SeedEmployee();

        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, harness.Context.EmployeeSpecialLeaves.Count());
        Assert.Equal(1, harness.TransactionCounter!.Committed);
        Assert.Equal(0, harness.TransactionCounter!.RolledBack);

        Assert.Single(logger.Errors);
        Assert.Contains(
            "notification",
            logger.Errors[0].Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(logger.Errors[0].Exception);
    }

    [Fact]
    public async Task Create_AuditRunsStrictlyAfterCommit()
    {
        var audit = new RecordingAuditService();

        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            auditService: audit);

        int? committedWhenAuditInvoked = null;
        audit.OnLogged = () =>
            committedWhenAuditInvoked = harness.TransactionCounter!.Committed;

        var employeeId = harness.SeedEmployee();

        var result = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(committedWhenAuditInvoked);
        Assert.Equal(1, committedWhenAuditInvoked);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Create_EditAndCancel_PersistPostCommitAuditEntries()
    {
        using var harness = new SpecialLeaveTestHarness();

        var audit = (RecordingAuditService)harness.AuditService;
        var employeeId = harness.SeedEmployee();

        var start = FutureStart;
        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                start));
        Assert.True(create.Success, create.Message);

        Assert.Contains(
            audit.Entries,
            e => e.Action == AuditActions.Create &&
                 e.EntityName == nameof(EmployeeSpecialLeave));

        var update = await harness.Service.UpdateAsync(
            create.Data!.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = start.AddDays(10) });
        Assert.True(update.Success, update.Message);

        Assert.Contains(
            audit.Entries,
            e => e.Action == AuditActions.Update &&
                 e.EntityName == nameof(EmployeeSpecialLeave));

        var cancel = await harness.Service.CancelAsync(
            create.Data.Id,
            "hr-user");
        Assert.True(cancel.Success, cancel.Message);

        Assert.Contains(
            audit.Entries,
            e => e.Action == AuditActions.Cancel &&
                 e.EntityName == nameof(EmployeeSpecialLeave));
    }

    // ------------------------------------------------------------------
    // Window 4 / D2: Cancel and Update post-commit failure independence
    // (the Create halves above were the Window 2 coverage; D2 extends the
    // same contract to every operation that has the post-commit blocks).
    // ------------------------------------------------------------------

    [Fact]
    public async Task Cancel_WhenAuditThrows_OperationStillCommitted_AndFailureRecorded()
    {
        var audit = new RecordingAuditService();

        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            auditService: audit);

        var logger = (RecordingLogger<EmployeeSpecialLeaveService>)
            harness.Logger;
        var employeeId = harness.SeedEmployee();

        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));
        Assert.True(create.Success, create.Message);

        // Audit starts failing only for the post-commit Cancel entry.
        audit.ThrowOnLog = new InvalidOperationException(
            "audit backend unavailable");
        logger.Errors.Clear();

        var cancel = await harness.Service.CancelAsync(
            create.Data!.Id,
            "hr-user");

        // Core operation succeeded and stayed committed (D2 contract).
        Assert.True(cancel.Success, cancel.Message);
        Assert.Equal(
            SpecialLeaveStatus.Cancelled,
            harness.Context.EmployeeSpecialLeaves
                .Single(x => x.Id == create.Data.Id).Status);
        Assert.Equal(2, harness.TransactionCounter!.Committed);
        Assert.Equal(0, harness.TransactionCounter!.RolledBack);

        // Failure recorded independently — not silent, not transactional.
        Assert.Single(logger.Errors);
        Assert.Contains(
            "audit",
            logger.Errors[0].Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(logger.Errors[0].Exception);

        // Only the Create entry landed; the thrown Cancel entry did not.
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Cancel_WhenNotificationThrows_OperationStillCommitted_AndFailureRecorded()
    {
        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            notificationService: new ThrowingNotificationService());

        var logger = (RecordingLogger<EmployeeSpecialLeaveService>)
            harness.Logger;
        var employeeId = harness.SeedEmployee();

        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));
        Assert.True(create.Success, create.Message);

        // Isolate the Cancel-phase notification failure (Create already
        // logged its own caught notification failure above).
        logger.Errors.Clear();

        var cancel = await harness.Service.CancelAsync(
            create.Data!.Id,
            "hr-user");

        Assert.True(cancel.Success, cancel.Message);
        Assert.Equal(
            SpecialLeaveStatus.Cancelled,
            harness.Context.EmployeeSpecialLeaves
                .Single(x => x.Id == create.Data.Id).Status);
        Assert.Equal(2, harness.TransactionCounter!.Committed);
        Assert.Equal(0, harness.TransactionCounter!.RolledBack);

        Assert.Single(logger.Errors);
        Assert.Contains(
            "notification",
            logger.Errors[0].Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(logger.Errors[0].Exception);
    }

    [Fact]
    public async Task Update_WhenAuditThrows_OperationStillCommitted_AndFailureRecorded()
    {
        // UpdateAsync has no notification block by design (service
        // doc-comment: "no notification (not required by any decision)");
        // its only post-commit side effect is audit — that is the D2 half
        // exercised here.
        var audit = new RecordingAuditService();

        using var harness = new SpecialLeaveTestHarness(
            countTransactions: true,
            auditService: audit);

        var logger = (RecordingLogger<EmployeeSpecialLeaveService>)
            harness.Logger;
        var employeeId = harness.SeedEmployee();

        var create = await harness.Service.CreateAsync(
            employeeId,
            "hr-user",
            harness.NewCreateDto(
                SpecialLeaveType.BereavementFirstDegree,
                FutureStart));
        Assert.True(create.Success, create.Message);

        audit.ThrowOnLog = new InvalidOperationException(
            "audit backend unavailable");
        logger.Errors.Clear();

        var newStart = FutureStart.AddDays(10);
        var update = await harness.Service.UpdateAsync(
            create.Data!.Id,
            "hr-user",
            new UpdateSpecialLeaveDto { StartDate = newStart });

        Assert.True(update.Success, update.Message);
        Assert.Equal(
            newStart,
            harness.Context.EmployeeSpecialLeaves
                .Single(x => x.Id == create.Data.Id).StartDate);
        Assert.Equal(2, harness.TransactionCounter!.Committed);
        Assert.Equal(0, harness.TransactionCounter!.RolledBack);

        Assert.Single(logger.Errors);
        Assert.Contains(
            "audit",
            logger.Errors[0].Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(logger.Errors[0].Exception);

        Assert.Single(audit.Entries);
    }
}
