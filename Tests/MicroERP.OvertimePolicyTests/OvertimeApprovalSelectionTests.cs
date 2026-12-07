using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MicroERP.OvertimePolicyTests;

/// <summary>
/// Permanent coverage for the server-side "Select All" snapshot introduced
/// for bulk overtime approval: exact Pending capture, the 5,000 cap,
/// exclusions, single-use tokens bound to the creating user, execution-time
/// revalidation and retention cleanup.
/// </summary>
public sealed class OvertimeApprovalSelectionTests
{
    private const string ApproverA = "approver-a";
    private const string ApproverB = "approver-b";

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"overtime-selection-{Guid.NewGuid()}")
            .ConfigureWarnings(warnings =>
                warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new ApplicationDbContext(options);
    }

    private static Department AddDepartment(ApplicationDbContext context)
    {
        var department = new Department
        {
            Code = "OPS",
            NameAr = "العمليات",
            NameEn = "Operations"
        };

        context.Departments.Add(department);
        context.SaveChanges();

        return department;
    }

    private static Employee AddEmployee(
        ApplicationDbContext context,
        int departmentId,
        string fullName)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString("N"),
            UserName = fullName,
            NormalizedUserName = fullName.ToUpperInvariant(),
            FullName = fullName
        };

        context.Users.Add(user);

        var employee = new Employee
        {
            UserId = user.Id,
            User = user,
            Phone = "0000000000",
            Salary = 1000m,
            HireDate = new DateTime(2020, 1, 1),
            Status = EmployeeStatus.Active,
            DepartmentId = departmentId
        };

        context.Employees.Add(employee);
        context.SaveChanges();

        return employee;
    }

    private static EmployeeOvertime AddOvertime(
        ApplicationDbContext context,
        int employeeId,
        DateTime startDateTime,
        OvertimeStatus status = OvertimeStatus.Pending)
    {
        var overtime = new EmployeeOvertime
        {
            EmployeeId = employeeId,
            StartDateTime = startDateTime,
            EndDateTime = startDateTime.AddHours(2),
            TotalMinutes = 120,
            HourlyRate = 50m,
            Multiplier = 1.5m,
            Amount = 150m,
            Type = OvertimeType.Normal,
            Status = status,
            Source = OvertimeSource.Manual,
            IsPaid = false
        };

        context.EmployeeOvertimes.Add(overtime);

        return overtime;
    }

    private static EmployeeOvertimeService CreateService(
        ApplicationDbContext context,
        ICurrentUserService currentUser,
        IAuditService auditService,
        IOvertimeApprovalSelectionStore selectionStore)
    {
        return new EmployeeOvertimeService(
            context,
            currentUser,
            auditService,
            new StubOvertimeCalculationService(),
            selectionStore);
    }

    [Fact]
    public async Task CreateSelection_CapturesOnlyPendingRowsMatchingFilter()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");
        var other = AddEmployee(context, department.Id, "Bob");

        var first = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2, 8, 0, 0));
        var second = AddOvertime(context, employee.Id, new DateTime(2026, 6, 3, 8, 0, 0));
        AddOvertime(context, employee.Id, new DateTime(2026, 6, 4, 8, 0, 0), OvertimeStatus.Approved);
        AddOvertime(context, other.Id, new DateTime(2026, 6, 5, 8, 0, 0));
        AddOvertime(context, employee.Id, new DateTime(2026, 1, 5, 8, 0, 0));

        await context.SaveChangesAsync();

        var currentUser = new StubCurrentUser { UserId = ApproverA };
        var store = new OvertimeApprovalSelectionStore(context);
        var service = CreateService(context, currentUser, new RecordingAuditService(), store);

        var result = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto
                {
                    EmployeeId = employee.Id,
                    FromDate = new DateTime(2026, 6, 1),
                    ToDate = new DateTime(2026, 6, 30)
                }
            });

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.EligibleCount);
        Assert.Equal(
            new[] { first.Id, second.Id }.OrderBy(id => id),
            result.Data.Ids.OrderBy(id => id));
        Assert.Equal(32, result.Data.Token.Length);

        var stored = await context.OvertimeApprovalSelections
            .SingleAsync(x => x.Token == result.Data.Token);

        Assert.Equal(ApproverA, stored.UserId);
        Assert.Equal(2, stored.EmployeeOvertimeIds.Count);
        Assert.True(stored.ExpiresAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task CreateSelection_AcceptsExactlyFiveThousandRows()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");

        for (var index = 0; index < 5000; index++)
        {
            AddOvertime(context, employee.Id, new DateTime(2026, 6, 1).AddMinutes(index));
        }

        await context.SaveChangesAsync();

        var service = CreateService(
            context,
            new StubCurrentUser { UserId = ApproverA },
            new RecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var result = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto { EmployeeId = employee.Id }
            });

        Assert.True(result.Success, result.Message);
        Assert.Equal(5000, result.Data!.EligibleCount);
    }

    [Fact]
    public async Task CreateSelection_RejectsMoreThanFiveThousandWithoutTruncating()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");

        for (var index = 0; index < 5001; index++)
        {
            AddOvertime(context, employee.Id, new DateTime(2026, 6, 1).AddMinutes(index));
        }

        await context.SaveChangesAsync();

        var service = CreateService(
            context,
            new StubCurrentUser { UserId = ApproverA },
            new RecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var result = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto { EmployeeId = employee.Id }
            });

        Assert.False(result.Success);
        Assert.Contains("5,000", result.Message);
        Assert.Contains("Narrow", result.Message);
        Assert.Empty(await context.OvertimeApprovalSelections.ToListAsync());
    }

    [Fact]
    public async Task BulkApprove_WithToken_AppliesExclusionsAndIsSingleUse()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");

        var first = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2, 8, 0, 0));
        var excluded = AddOvertime(context, employee.Id, new DateTime(2026, 6, 3, 8, 0, 0));
        var third = AddOvertime(context, employee.Id, new DateTime(2026, 6, 4, 8, 0, 0));

        await context.SaveChangesAsync();

        var currentUser = new StubCurrentUser { UserId = ApproverA };
        var audit = new RecordingAuditService();
        var store = new OvertimeApprovalSelectionStore(context);
        var service = CreateService(context, currentUser, audit, store);

        var selection = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto { EmployeeId = employee.Id }
            });

        Assert.True(selection.Success, selection.Message);

        var approve = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                SelectionToken = selection.Data!.Token,
                ExcludedIds = new List<int> { excluded.Id }
            });

        Assert.True(approve.Success, approve.Message);
        Assert.Equal(2, approve.Data!.ApprovedCount);
        Assert.Equal(0, approve.Data.SkippedCount);
        Assert.Equal(2, audit.Entries.Count);

        var statuses = await context.EmployeeOvertimes
            .AsNoTracking()
            .Where(x => x.Id == first.Id || x.Id == excluded.Id || x.Id == third.Id)
            .ToDictionaryAsync(x => x.Id, x => x.Status);

        Assert.Equal(OvertimeStatus.Approved, statuses[first.Id]);
        Assert.Equal(OvertimeStatus.Pending, statuses[excluded.Id]);
        Assert.Equal(OvertimeStatus.Approved, statuses[third.Id]);

        var consumed = await context.OvertimeApprovalSelections
            .SingleAsync(x => x.Token == selection.Data.Token);

        Assert.NotNull(consumed.ConsumedAtUtc);

        var replay = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                SelectionToken = selection.Data.Token
            });

        Assert.False(replay.Success);
        Assert.Contains("expired", replay.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BulkApprove_WithToken_IsBoundToCreatingUser()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");
        var pending = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2, 8, 0, 0));

        await context.SaveChangesAsync();

        var currentUser = new StubCurrentUser { UserId = ApproverA };
        var service = CreateService(
            context,
            currentUser,
            new RecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var selection = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto { EmployeeId = employee.Id }
            });

        Assert.True(selection.Success, selection.Message);

        currentUser.UserId = ApproverB;

        var result = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                SelectionToken = selection.Data!.Token
            });

        Assert.False(result.Success);

        var row = await context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync(x => x.Id == pending.Id);

        Assert.Equal(OvertimeStatus.Pending, row.Status);

        var stored = await context.OvertimeApprovalSelections
            .AsNoTracking()
            .SingleAsync(x => x.Token == selection.Data.Token);

        Assert.Null(stored.ConsumedAtUtc);
    }

    [Fact]
    public async Task BulkApprove_WithToken_RevalidatesPendingAtExecution()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");

        var pending = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2, 8, 0, 0));
        var changed = AddOvertime(context, employee.Id, new DateTime(2026, 6, 3, 8, 0, 0));

        await context.SaveChangesAsync();

        var service = CreateService(
            context,
            new StubCurrentUser { UserId = ApproverA },
            new RecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var selection = await service.CreateApprovalSelectionAsync(
            new CreateOvertimeApprovalSelectionDto
            {
                Filter = new OvertimeReportFilterDto { EmployeeId = employee.Id }
            });

        Assert.True(selection.Success, selection.Message);

        // Another actor approves one row after the snapshot was captured.
        var tracked = await context.EmployeeOvertimes.SingleAsync(x => x.Id == changed.Id);
        tracked.Status = OvertimeStatus.Approved;
        tracked.ApprovedOn = DateTime.UtcNow;
        tracked.ApprovedByUserId = "someone-else";
        await context.SaveChangesAsync();

        var result = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                SelectionToken = selection.Data!.Token
            });

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data!.ApprovedCount);
        Assert.Equal(1, result.Data.SkippedCount);
        Assert.Contains(
            result.Data.Skipped,
            item => item.Id == changed.Id &&
                    item.Reason == "Only pending requests can be approved.");

        var approved = await context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync(x => x.Id == pending.Id);

        Assert.Equal(OvertimeStatus.Approved, approved.Status);
        Assert.Equal(ApproverA, approved.ApprovedByUserId);
    }

    [Fact]
    public async Task BulkApprove_ExplicitIdsMode_StillWorks()
    {
        await using var context = CreateContext();

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Alice");

        var first = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2, 8, 0, 0));
        var second = AddOvertime(context, employee.Id, new DateTime(2026, 6, 3, 8, 0, 0));

        await context.SaveChangesAsync();

        var audit = new RecordingAuditService();
        var service = CreateService(
            context,
            new StubCurrentUser { UserId = ApproverA },
            audit,
            new OvertimeApprovalSelectionStore(context));

        var result = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                Ids = new List<int> { first.Id, second.Id }
            });

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Data!.ApprovedCount);
        Assert.Equal(0, result.Data.SkippedCount);
        Assert.Equal(2, audit.Entries.Count);
        Assert.Empty(await context.OvertimeApprovalSelections.ToListAsync());
    }

    [Fact]
    public async Task Cleanup_RemovesOnlySnapshotsPastRetention()
    {
        await using var context = CreateContext();

        var now = DateTime.UtcNow;

        context.OvertimeApprovalSelections.AddRange(
            new OvertimeApprovalSelection
            {
                Token = Guid.NewGuid().ToString("N"),
                UserId = ApproverA,
                CreatedAtUtc = now.AddDays(-3),
                ExpiresAtUtc = now.AddDays(-2),
                EligibleCount = 1,
                EmployeeOvertimeIds = new List<int> { 1 }
            },
            new OvertimeApprovalSelection
            {
                Token = Guid.NewGuid().ToString("N"),
                UserId = ApproverA,
                CreatedAtUtc = now.AddHours(-2),
                ExpiresAtUtc = now.AddHours(-1),
                EligibleCount = 1,
                EmployeeOvertimeIds = new List<int> { 2 }
            },
            new OvertimeApprovalSelection
            {
                Token = Guid.NewGuid().ToString("N"),
                UserId = ApproverA,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddHours(1),
                EligibleCount = 1,
                EmployeeOvertimeIds = new List<int> { 3 }
            });

        await context.SaveChangesAsync();

        var cleanup = new OvertimeApprovalSelectionCleanupService(
            context,
            NullLogger<OvertimeApprovalSelectionCleanupService>.Instance);

        var deleted = await cleanup.CleanupExpiredSelectionsAsync();

        Assert.Equal(1, deleted);
        Assert.Equal(
            2,
            await context.OvertimeApprovalSelections.CountAsync());
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string? UserId { get; set; } = ApproverA;

        public string? UserName => UserId;

        public bool IsAuthenticated => !string.IsNullOrWhiteSpace(UserId);
    }

    private sealed class RecordingAuditService : IAuditService
    {
        public List<AuditLogEntry> Entries { get; } = new();

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto)
            => Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("Not used."));

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id)
            => Task.FromResult(
                Result<AuditLogDetailsDto>.Failure("Not used."));

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20)
            => Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("Not used."));

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
            => Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("Not used."));

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(
                new AuditLogEntry(
                    action,
                    entityName,
                    entityId,
                    oldValues,
                    newValues));

            return Task.CompletedTask;
        }
    }

    private sealed class StubOvertimeCalculationService
        : IOvertimeCalculationService
    {
        public Task<decimal> GetBasicSalaryAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => Task.FromResult(0m);

        public decimal GetMultiplier(
            OvertimePolicy policy,
            OvertimeType type)
            => 1m;

        public (decimal HourlyRate, decimal Amount) CalculateOvertimeAmount(
            int totalMinutes,
            decimal multiplier,
            decimal basicSalary,
            decimal totalWorkingMinutes)
            => (0m, 0m);
    }
}
