using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeSpecialLeaves.Services;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace MicroERP.SpecialLeaveTests;

internal sealed class SpecialLeaveTestHarness : IDisposable
{
    public DbContextOptions<ApplicationDbContext> Options { get; }

    public ApplicationDbContext Context { get; }

    public IEmployeeSpecialLeaveOperationGate Gate { get; }

    public IEmployeeSpecialLeaveOperationSnapshotStore SnapshotStore { get; }

    public EmployeeSpecialLeaveService Service { get; }

    /// <summary>
    /// The logger passed to the service (Agent 4 Q5 doubles by default).
    /// </summary>
    public ILogger<EmployeeSpecialLeaveService> Logger { get; }

    /// <summary>
    /// The audit service passed to the service (Agent 4 Q5 doubles by
    /// default — records, never throws).
    /// </summary>
    public IAuditService AuditService { get; }

    /// <summary>
    /// Transaction counters when the harness was created with
    /// <c>countTransactions: true</c>; otherwise <c>null</c>.
    /// </summary>
    public TransactionCounter? TransactionCounter =>
        (Context as CountingApplicationDbContext)?.Counter;

    public SpecialLeaveTestHarness(
        DbContextOptions<ApplicationDbContext>? options = null,
        IEmployeeSpecialLeaveOperationGate? gate = null,
        bool countTransactions = false,
        ILogger<EmployeeSpecialLeaveService>? logger = null,
        IAuditService? auditService = null,
        INotificationService? notificationService = null)
    {
        // Q6/Q5 (Agent 2): InMemory throws on BeginTransaction unless the
        // TransactionIgnoredWarning is ignored; shared options let sibling
        // harnesses address the SAME InMemory store.
        Options = options
            ?? new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase($"special-leave-{Guid.NewGuid()}")
                .ConfigureWarnings(x =>
                    x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

        Context = countTransactions
            ? new CountingApplicationDbContext(Options)
            : new ApplicationDbContext(Options);

        // Applies the LeavePolicySeeder HasData model to the InMemory store
        // (create flow looks up the special-leave policy by type).
        Context.Database.EnsureCreated();

        // R-1c (Agent 4): fixture simulates a CONFIGURED system —
        // production seeds ship MaximumDaysPerRequest = 0 for every policy
        // row (migration 20261109230804) and MaximumDaysPerYear = 0 for
        // special types (LeavePolicySeeder), which under Q8 means special
        // leave creation is disabled until an admin configures the cap.
        // The fixture therefore assigns explicit positive caps (the
        // historical seeded values) so the 31 existing tests keep their
        // durations; Q8 tests override this to 0 explicitly.
        var configuredCaps = new Dictionary<LeaveType, int>
        {
            [LeaveType.Maternity] = 60,
            [LeaveType.Paternity] = 5,
            [LeaveType.BereavementFirstDegree] = 7,
            [LeaveType.BereavementSecondDegree] = 3,
            [LeaveType.Marriage] = 30
        };

        var specialPolicyTypes = configuredCaps.Keys.ToArray();

        foreach (var policy in Context.LeavePolicies
                     .Where(x => specialPolicyTypes.Contains(x.LeaveType)))
        {
            policy.MaximumDaysPerRequest = configuredCaps[policy.LeaveType];
        }

        Context.SaveChanges();

        Gate = gate ?? new EmployeeSpecialLeaveOperationGate();

        SnapshotStore = new EmployeeSpecialLeaveOperationSnapshotStore(Context);

        Logger = logger ?? new RecordingLogger<EmployeeSpecialLeaveService>();

        AuditService = auditService ?? new RecordingAuditService();

        Service = new EmployeeSpecialLeaveService(
            Context,
            new StubSpecialLeaveQueries(),
            new StubFileStorageService(),
            notificationService ?? new StubNotificationService(),
            SnapshotStore,
            Gate,
            Logger,
            AuditService);
    }

    /// <summary>
    /// Simulates a second DI scope: same InMemory store (shared options)
    /// and the same singleton gate instance as this harness.
    /// </summary>
    public SpecialLeaveTestHarness CreateSiblingHarness()
    {
        return new SpecialLeaveTestHarness(Options, Gate);
    }

    public void Dispose()
    {
        Context.Dispose();
    }

    public int SeedEmployee()
    {
        var user = new ApplicationUser
        {
            Id = $"user-{Guid.NewGuid()}",
            UserName = "special-leave-tester",
            FullName = "Special Leave Tester"
        };

        Context.Users.Add(user);

        var department = new Department
        {
            Code = "SLT",
            NameAr = "القسم",
            NameEn = "Special Leave Dept"
        };

        Context.Departments.Add(department);

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 1000m,
            HireDate = new DateTime(2020, 1, 1),
            Status = EmployeeStatus.Active,
            User = user,
            UserId = user.Id,
            Department = department
        };

        Context.Employees.Add(employee);
        Context.SaveChanges();

        return employee.Id;
    }

    public void SeedBalance(
        int employeeId,
        LeaveType leaveType,
        int year,
        int usedDays,
        int totalDays = 30)
    {
        Context.EmployeeLeaveBalances.Add(new EmployeeLeaveBalance
        {
            EmployeeId = employeeId,
            Year = year,
            LeaveType = leaveType,
            TotalDays = totalDays,
            UsedDays = usedDays
        });

        Context.SaveChanges();
    }

    public EmployeeLeaveBalance GetBalance(
        int employeeId,
        LeaveType leaveType,
        int year)
    {
        return Context.EmployeeLeaveBalances
            .Single(x =>
                x.EmployeeId == employeeId &&
                x.LeaveType == leaveType &&
                x.Year == year);
    }

    public EmployeeLeave SeedApprovedLeave(
        int employeeId,
        LeaveType leaveType,
        DateOnly startDate,
        DateOnly endDate,
        int annualDays,
        int sickDays,
        int emergencyDays,
        int unpaidDays,
        int totalDays)
    {
        var leave = new EmployeeLeave
        {
            EmployeeId = employeeId,
            LeaveType = leaveType,
            StartDate = startDate,
            EndDate = endDate,
            AnnualDays = annualDays,
            SickDays = sickDays,
            EmergencyDays = emergencyDays,
            UnpaidDays = unpaidDays,
            TotalDays = totalDays,
            Status = LeaveStatus.Approved,
            Reason = "seeded regular leave"
        };

        Context.EmployeeLeaves.Add(leave);
        Context.SaveChanges();

        return leave;
    }

    public EmployeeSpecialLeave SeedLegacySpecialLeave(
        int employeeId,
        DateOnly startDate,
        DateOnly endDate,
        int totalDays)
    {
        var specialLeave = new EmployeeSpecialLeave
        {
            EmployeeId = employeeId,
            Type = SpecialLeaveType.BereavementFirstDegree,
            StartDate = startDate,
            EndDate = endDate,
            TotalDays = totalDays,
            Reason = "legacy special leave without snapshot",
            Status = SpecialLeaveStatus.Approved,
            ApprovedByUserId = "hr-user",
            ApprovedOn = DateTime.UtcNow
        };

        Context.EmployeeSpecialLeaves.Add(specialLeave);
        Context.SaveChanges();

        return specialLeave;
    }

    public CreateSpecialLeaveDto NewCreateDto(
        SpecialLeaveType type,
        DateOnly startDate)
    {
        return new CreateSpecialLeaveDto
        {
            Type = type,
            StartDate = startDate,
            Reason = "special leave request"
        };
    }
}

internal sealed class StubSpecialLeaveQueries : IEmployeeSpecialLeaveQueries
{
    public Task<SpecialLeaveDto?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<SpecialLeaveDto?>(new SpecialLeaveDto
        {
            Id = id,
            EmployeeId = 0,
            EmployeeName = "Test Employee",
            TypeId = 7,
            Type = nameof(SpecialLeaveType.BereavementFirstDegree),
            StatusId = (int)SpecialLeaveStatus.Approved,
            Status = nameof(SpecialLeaveStatus.Approved)
        });
    }

    public Task<List<SpecialLeaveDto>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new List<SpecialLeaveDto>());
    }
}

internal sealed class StubNotificationService : INotificationService
{
    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default)
    {
        return Task.FromResult(Result<NotificationDto>.Succeeded(
            new NotificationDto()));
    }

    public Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default)
    {
        return Task.FromResult(Result.Succeeded());
    }

    public Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default)
    {
        return Task.FromResult(Result.Succeeded());
    }
}

internal sealed class StubFileStorageService : IFileStorageService
{
    public Task<Result<string>> SaveFileAsync(
        IFormFile file,
        string folder,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<string>.Failure("not used"));
    }

    public Task<Result> DeleteFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result.Succeeded());
    }

    public Task<Result<FileStreamResult>> GetFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<FileStreamResult>.Failure("not used"));
    }
}
