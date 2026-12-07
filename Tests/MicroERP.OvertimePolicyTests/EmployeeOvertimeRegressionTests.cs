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
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.OvertimePolicyTests;

/// <summary>
/// Permanent regression coverage for the focused Overtime improvements:
/// deterministic pagination metadata, the batched bulk-approval audit write,
/// the no-tracking employee lookup in manual creation, and the early
/// not-found check in update.
/// </summary>
public sealed class EmployeeOvertimeRegressionTests
{
    private const string Approver = "overtime-approver";

    // =========================================================
    // Pagination
    // =========================================================

    [Fact]
    public async Task GetPendingAsync_ReturnsAccurateTotalCountAndNormalizedPageMetadata()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Pending Employee");

        for (var index = 0; index < 5; index++)
        {
            AddOvertime(
                context,
                employee.Id,
                new DateTime(2026, 6, 1).AddDays(index));
        }

        AddOvertime(
            context,
            employee.Id,
            new DateTime(2026, 7, 1),
            OvertimeStatus.Approved);

        await context.SaveChangesAsync();

        var queries = new EmployeeOvertimeQueries(context);

        var page = await queries.GetPendingAsync(
            cancellationToken: default,
            pageNumber: 2,
            pageSize: 2);

        Assert.True(page.Success, page.Message);
        Assert.NotNull(page.Data);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(2, page.Data!.Count);
        Assert.All(page.Data, item => Assert.Equal(OvertimeStatus.Pending, item.Status));

        var normalized = await queries.GetPendingAsync(
            cancellationToken: default,
            pageNumber: 0,
            pageSize: 5000);

        Assert.True(normalized.Success, normalized.Message);
        Assert.Equal(5, normalized.TotalCount);
        Assert.Equal(1, normalized.PageNumber);
        Assert.Equal(200, normalized.PageSize);
        Assert.Equal(5, normalized.Data!.Count);
    }

    [Fact]
    public async Task GetUnpaidAsync_ReturnsAccurateTotalCountAndStableAscendingOrder()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Unpaid Employee");

        for (var index = 0; index < 4; index++)
        {
            AddOvertime(
                context,
                employee.Id,
                new DateTime(2026, 6, 1).AddDays(index),
                OvertimeStatus.Approved);
        }

        AddOvertime(
            context,
            employee.Id,
            new DateTime(2026, 6, 10),
            OvertimeStatus.Approved,
            isPaid: true);

        AddOvertime(
            context,
            employee.Id,
            new DateTime(2026, 6, 11),
            OvertimeStatus.Pending);

        await context.SaveChangesAsync();

        var queries = new EmployeeOvertimeQueries(context);

        var page = await queries.GetUnpaidAsync(
            cancellationToken: default,
            pageNumber: 1,
            pageSize: 3);

        Assert.True(page.Success, page.Message);
        Assert.NotNull(page.Data);
        Assert.Equal(4, page.TotalCount);
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(3, page.PageSize);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(3, page.Data!.Count);
        Assert.All(
            page.Data,
            item =>
            {
                Assert.Equal(OvertimeStatus.Approved, item.Status);
                Assert.False(item.IsPaid);
            });

        Assert.Equal(
            page.Data.OrderBy(x => x.StartDateTime).Select(x => x.Id),
            page.Data.Select(x => x.Id));

        var secondPage = await queries.GetUnpaidAsync(
            cancellationToken: default,
            pageNumber: 2,
            pageSize: 3);

        Assert.True(secondPage.Success, secondPage.Message);
        Assert.Single(secondPage.Data!);
        Assert.Equal(4, secondPage.TotalCount);
    }

    [Fact]
    public async Task GetEmployeeHistoryAsync_PagesOnlyTheRequestedEmployeeAndCountsTheFilteredSet()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "History Employee");
        var other = AddEmployee(context, department.Id, "Other Employee");

        for (var index = 0; index < 5; index++)
        {
            AddOvertime(
                context,
                employee.Id,
                new DateTime(2026, 6, 1).AddDays(index));
        }

        for (var index = 0; index < 2; index++)
        {
            AddOvertime(
                context,
                other.Id,
                new DateTime(2026, 7, 1).AddDays(index));
        }

        await context.SaveChangesAsync();

        var queries = new EmployeeOvertimeQueries(context);

        var page = await queries.GetEmployeeHistoryAsync(
            employee.Id,
            cancellationToken: default,
            pageNumber: 2,
            pageSize: 2);

        Assert.True(page.Success, page.Message);
        Assert.NotNull(page.Data);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(2, page.Data!.Count);
        Assert.All(page.Data, item => Assert.Equal(employee.Id, item.EmployeeId));

        Assert.Equal(
            page.Data.OrderByDescending(x => x.StartDateTime).ThenByDescending(x => x.Id).Select(x => x.Id),
            page.Data.Select(x => x.Id));
    }

    [Fact]
    public async Task GetAllAsync_ReturnsAccurateTotalCountAndPagesAcrossTheWholeOrderedSet()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "All Employee");

        for (var index = 0; index < 6; index++)
        {
            AddOvertime(
                context,
                employee.Id,
                new DateTime(2026, 6, 1).AddDays(index),
                index % 2 == 0
                    ? OvertimeStatus.Pending
                    : OvertimeStatus.Approved);
        }

        await context.SaveChangesAsync();

        var queries = new EmployeeOvertimeQueries(context);

        var page = await queries.GetAllAsync(
            cancellationToken: default,
            pageNumber: 2,
            pageSize: 2);

        Assert.True(page.Success, page.Message);
        Assert.NotNull(page.Data);
        Assert.Equal(6, page.TotalCount);
        Assert.Equal(2, page.PageNumber);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(2, page.Data!.Count);

        Assert.Equal(
            page.Data.OrderByDescending(x => x.StartDateTime).ThenByDescending(x => x.Id).Select(x => x.Id),
            page.Data.Select(x => x.Id));

        var firstPage = await queries.GetAllAsync(
            cancellationToken: default,
            pageNumber: 1,
            pageSize: 2);

        Assert.Equal(6, firstPage.TotalCount);
        Assert.Equal(3, firstPage.TotalPages);
        Assert.Equal(2, firstPage.Data!.Count);
        Assert.Empty(
            firstPage.Data.Select(x => x.Id)
                .Intersect(page.Data.Select(x => x.Id)));
    }

    // =========================================================
    // Bulk approve: batch audit + single atomic save
    // =========================================================

    [Fact]
    public async Task BulkApproveAsync_WritesOneAuditBatchAndOneAtomicSave()
    {
        var interceptor = new SaveChangesCounterInterceptor();
        await using var context = CreateContext(interceptor);
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Bulk Employee");

        var first = AddOvertime(context, employee.Id, new DateTime(2026, 6, 1));
        var second = AddOvertime(context, employee.Id, new DateTime(2026, 6, 2));
        var third = AddOvertime(context, employee.Id, new DateTime(2026, 6, 3));

        await context.SaveChangesAsync();

        interceptor.Reset();

        var audit = new BatchRecordingAuditService();
        var service = CreateService(
            context,
            new StubCurrentUser { UserId = Approver },
            audit,
            new OvertimeApprovalSelectionStore(context));

        var result = await service.BulkApproveAsync(
            new BulkApproveOvertimeDto
            {
                Ids = new List<int> { first.Id, second.Id, third.Id }
            });

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, result.Data!.ApprovedCount);
        Assert.Equal(0, result.Data.SkippedCount);

        Assert.Equal(1, audit.BatchCalls);
        Assert.Equal(0, audit.IndividualCalls);
        Assert.Equal(3, audit.BatchEntries.Count);

        Assert.Equal(1, interceptor.Calls);

        var statuses = await context.EmployeeOvertimes
            .AsNoTracking()
            .Where(x => x.Id == first.Id || x.Id == second.Id || x.Id == third.Id)
            .ToListAsync();

        Assert.All(statuses, row =>
        {
            Assert.Equal(OvertimeStatus.Approved, row.Status);
            Assert.Equal(Approver, row.ApprovedByUserId);
            Assert.NotNull(row.ApprovedOn);
        });
    }

    [Fact]
    public async Task BulkApproveAsync_BatchAuditFailurePropagatesSoTheTransactionCannotCommit()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Failure Employee");
        var overtime = AddOvertime(context, employee.Id, new DateTime(2026, 6, 1));

        await context.SaveChangesAsync();

        var service = CreateService(
            context,
            new StubCurrentUser { UserId = Approver },
            new ThrowingBatchAuditService(),
            new OvertimeApprovalSelectionStore(context));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.BulkApproveAsync(
                new BulkApproveOvertimeDto
                {
                    Ids = new List<int> { overtime.Id }
                }));
    }

    // =========================================================
    // Create manual optimization + update ordering
    // =========================================================

    [Fact]
    public async Task CreateManualOvertimeAsync_DoesNotTrackTheEmployeeLookup()
    {
        await using var context = CreateContext();
        var department = AddDepartment(context);

        var schedule = new WorkSchedule
        {
            Name = "Standard",
            FirstShiftStart = new TimeOnly(9, 0),
            FirstShiftEnd = new TimeOnly(17, 0),
            IsDefault = true
        };

        context.WorkSchedules.Add(schedule);
        await context.SaveChangesAsync();

        var employee = AddEmployee(
            context,
            department.Id,
            "Manual Employee",
            schedule.Id);

        context.OvertimePolicies.Add(
            new OvertimePolicy
            {
                Name = "Default",
                IsDefault = true,
                MaxHoursPerDay = 4,
                NormalMultiplier = 1.5m,
                MinimumNormalOvertimeMinutes = 0
            });

        context.PayrollPolicys.Add(
            new PayrollPolicy
            {
                Name = "Default",
                IsDefault = true,
                WorkingDays = 22,
                WorkingMinutesPerDay = 480
            });

        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var service = CreateService(
            context,
            new StubCurrentUser { UserId = Approver },
            new BatchRecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var result = await service.CreateManualOvertimeAsync(
            new CreateManualOvertimeDto
            {
                EmployeeId = employee.Id,
                StartDateTime = new DateTime(2026, 6, 1, 18, 0, 0),
                EndDateTime = new DateTime(2026, 6, 1, 20, 0, 0),
                Type = OvertimeType.Normal,
                Reason = "Regression"
            });

        Assert.True(result.Success, result.Message);

        Assert.Empty(context.ChangeTracker.Entries<Employee>());
        Assert.Empty(context.ChangeTracker.Entries<WorkSchedule>());

        var stored = await context.EmployeeOvertimes
            .AsNoTracking()
            .SingleAsync();

        Assert.Equal(employee.Id, stored.EmployeeId);
        Assert.Equal(120, stored.TotalMinutes);
        Assert.Equal(OvertimeStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task UpdateOvertimeAsync_ChecksMissingRecordBeforeLookingUpThePolicy()
    {
        await using var context = CreateContext();
        var service = CreateService(
            context,
            new StubCurrentUser { UserId = Approver },
            new BatchRecordingAuditService(),
            new OvertimeApprovalSelectionStore(context));

        var missing = await service.UpdateOvertimeAsync(
            999,
            new UpdateOvertimeDto());

        Assert.False(missing.Success);
        Assert.Equal("Overtime record not found.", missing.Message);

        var department = AddDepartment(context);
        var employee = AddEmployee(context, department.Id, "Update Employee");
        var overtime = AddOvertime(context, employee.Id, new DateTime(2026, 6, 1));
        await context.SaveChangesAsync();

        var policyMissing = await service.UpdateOvertimeAsync(
            overtime.Id,
            new UpdateOvertimeDto());

        Assert.False(policyMissing.Success);
        Assert.Equal("Default overtime policy not found.", policyMissing.Message);
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static ApplicationDbContext CreateContext(
        SaveChangesCounterInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"overtime-regression-{Guid.NewGuid()}")
            .ConfigureWarnings(warnings =>
                warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning));

        if (interceptor != null)
        {
            builder.AddInterceptors(interceptor);
        }

        return new ApplicationDbContext(builder.Options);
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
        string fullName,
        int? workScheduleId = null)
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
            DepartmentId = departmentId,
            WorkScheduleId = workScheduleId
        };

        context.Employees.Add(employee);
        context.SaveChanges();

        return employee;
    }

    private static EmployeeOvertime AddOvertime(
        ApplicationDbContext context,
        int employeeId,
        DateTime startDateTime,
        OvertimeStatus status = OvertimeStatus.Pending,
        bool isPaid = false)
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
            IsPaid = isPaid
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

    private sealed class SaveChangesCounterInterceptor : SaveChangesInterceptor
    {
        public int Calls { get; private set; }

        public void Reset()
        {
            Calls = 0;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            return base.SavingChangesAsync(
                eventData,
                result,
                cancellationToken);
        }
    }

    private class BatchRecordingAuditService : IAuditService
    {
        public int BatchCalls { get; private set; }

        public int IndividualCalls { get; private set; }

        public List<AuditLogEntry> BatchEntries { get; } = new();

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto)
            => throw new NotSupportedException();

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id)
            => throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20)
            => throw new NotSupportedException();

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            IndividualCalls++;

            return Task.CompletedTask;
        }

        public virtual Task LogBatchAsync(
            IReadOnlyCollection<AuditLogEntry> entries,
            CancellationToken cancellationToken = default)
        {
            BatchCalls++;
            BatchEntries.AddRange(entries);

            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingBatchAuditService : BatchRecordingAuditService
    {
        public override Task LogBatchAsync(
            IReadOnlyCollection<AuditLogEntry> entries,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Audit batch failed.");
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string? UserId { get; set; } = Approver;

        public string? UserName => UserId;

        public bool IsAuthenticated => !string.IsNullOrWhiteSpace(UserId);
    }

    private sealed class StubOvertimeCalculationService
        : IOvertimeCalculationService
    {
        public Task<decimal> GetBasicSalaryAsync(
            int employeeId,
            CancellationToken cancellationToken)
            => Task.FromResult(1000m);

        public decimal GetMultiplier(
            OvertimePolicy policy,
            OvertimeType type)
            => 1.5m;

        public (decimal HourlyRate, decimal Amount) CalculateOvertimeAmount(
            int totalMinutes,
            decimal multiplier,
            decimal basicSalary,
            decimal totalWorkingMinutes)
            => (50m, 100m);
    }
}
