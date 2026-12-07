using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Auth.DTOs;
using MicroERP.Application.Features.Documents.EmployeeDocuments.DTOs;
using MicroERP.Application.Features.Documents.EmployeeDocuments.Interfaces;
using MicroERP.Application.Features.Employees.Services;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Positions.Queries;
using MicroERP.Application.Features.Positions.Services;
using MicroERP.Application.Features.Recruitment.Applications.Queries;
using MicroERP.Application.Features.Recruitment.Hiring.Services;
using MicroERP.Application.Features.Recruitment.JobVacancies.DTOs;
using MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using MicroERP.Persistence.Services;

namespace MicroERP.ConcurrencyTests;

// All test classes that share the single disposable LocalDB database
// (MicroERP_R1L2E_Test) must join this collection so xunit never runs
// them in parallel against the same database name.
[CollectionDefinition("SqlServerTests")]
public sealed class SqlServerTestsCollection
{
}

public sealed class TestEnvironment : IDisposable
{
    public const string DatabaseName = "MicroERP_R1L2E_Test";

    public static readonly string ConnectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60";

    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60";

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly Microsoft.Data.SqlClient.SqlConnection _keepAlive;

    public TestEnvironment()
    {
        ExecuteMaster(
            "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
            "BEGIN " +
            "ALTER DATABASE [" + DatabaseName + "] " +
            "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            "DROP DATABASE [" + DatabaseName + "]; " +
            "END");

        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        using (var context = new ApplicationDbContext(_options))
        {
            context.Database.EnsureCreated();

            // R1-L2F: EnsureCreated builds schema from the EF model and
            // does not run migrations, so the database-level hiring
            // capacity triggers must be installed explicitly. The SQL is
            // shared with migration 20261011120000_AddHiringCapacityTriggers
            // to guarantee identical definitions.
            context.Database.ExecuteSqlRaw(
                MicroERP.Persistence.Migrations
                    .AddHiringCapacityTriggers.HiringCapacityTriggerSql);
            context.Database.ExecuteSqlRaw(
                MicroERP.Persistence.Migrations
                    .AddHiringCapacityTriggers.OpeningsGuardTriggerSql);
        }

        _keepAlive = new Microsoft.Data.SqlClient.SqlConnection(ConnectionString);
        _keepAlive.Open();
    }

    public TestActor CreateActor() => new(_options);

    public void Dispose()
    {
        _keepAlive.Dispose();
        Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();

        ExecuteMaster(
            "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
            "BEGIN " +
            "ALTER DATABASE [" + DatabaseName + "] " +
            "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            "DROP DATABASE [" + DatabaseName + "]; " +
            "END");
    }

    private static void ExecuteMaster(string sql)
    {
        using var connection = new SqlConnection(MasterConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

public sealed class TestActor : IAsyncDisposable
{
    public ApplicationDbContext Context { get; }

    public PositionService PositionService { get; }

    public EmployeeService EmployeeService { get; }

    public HiringService HiringService { get; }

    public TestActor(DbContextOptions<ApplicationDbContext> options)
    {
        Context = new ApplicationDbContext(options, new FakeCurrentUser());

        var unitOfWork = new UnitOfWork(Context);
        var positionLock = new PositionAssignmentLock(Context, unitOfWork);
        var positionQueries = new PositionQueries(Context);
        var employeeQueries = new EmployeeQueries(Context);
        var departmentQueries = new DepartmentQueries(Context);
        var jobApplicationQueries = new JobApplicationQueries(Context);
        var audit = new NoOpAuditService();
        var notifications = new NoOpNotificationService();

        PositionService = new PositionService(
            Context,
            positionQueries,
            positionLock,
            audit,
            notifications);

        EmployeeService = new EmployeeService(
            Context,
            new ThrowingIdentityService(),
            unitOfWork,
            positionLock,
            audit,
            employeeQueries,
            departmentQueries,
            new NoOpLeaveBalanceGenerator(),
            new NoOpEmployeeDocumentService(),
            notifications,
            new NullRecipientResolver());

        HiringService = new HiringService(
            Context,
            positionLock,
            jobApplicationQueries,
            new NoOpJobVacancyService(),
            employeeQueries,
            positionQueries,
            new NoOpLeaveBalanceGenerator(),
            new ThrowingIdentityService(),
            audit,
            notifications,
            new FakeCurrentUser(),
            Microsoft.Extensions.Logging.Abstractions
                .NullLogger<HiringService>.Instance);
    }

    public ValueTask DisposeAsync() => Context.DisposeAsync();
}

public sealed record OpOutcome<T>(
    T Value,
    long ElapsedMs,
    DateTime StartedUtc,
    DateTime EndedUtc);

public static class ConcurrencyGate
{
    public static async Task<OpOutcome<T>[]> RunConcurrently<T>(
        params Func<Task<T>>[] operations)
    {
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = operations.Select(operation => Task.Run(async () =>
        {
            await gate.Task;

            var started = DateTime.UtcNow;
            var stopwatch = Stopwatch.StartNew();
            var value = await operation();
            stopwatch.Stop();

            return new OpOutcome<T>(
                value,
                stopwatch.ElapsedMilliseconds,
                started,
                DateTime.UtcNow);
        })).ToArray();

        gate.SetResult();

        return await Task.WhenAll(tasks);
    }

    public static void AssertExecutedConcurrently<T>(
        OpOutcome<T> first,
        OpOutcome<T> second,
        long minimumOverlapMs = 1)
    {
        var wallMs =
            (Math.Max(first.EndedUtc.Ticks, second.EndedUtc.Ticks) -
             Math.Min(first.StartedUtc.Ticks, second.StartedUtc.Ticks)) /
            TimeSpan.TicksPerMillisecond;

        var sumMs = first.ElapsedMs + second.ElapsedMs;

        Assert.True(
            sumMs > wallMs + minimumOverlapMs,
            $"Operations did not overlap: sum={sumMs}ms wall={wallMs}ms " +
            $"(op1 {first.ElapsedMs}ms, op2 {second.ElapsedMs}ms). " +
            "Lock-wait contention is expected for same-position races.");
    }
}

public sealed class FakeCurrentUser : ICurrentUserService
{
    public string UserId => "r1l2e-test-actor";

    public string UserName => "r1l2e-test-actor";

    public bool IsAuthenticated => true;
}

public sealed class NoOpAuditService : IAuditService
{
    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
        Task.FromResult(Result<AuditLogDetailsDto>.Failure("noop"));

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<PagedResult<AuditLogDto>>.Failure("noop"));

    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class NoOpNotificationService : INotificationService
{
    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default) =>
        Task.FromResult(Result<NotificationDto>.Failure("noop"));

    public Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default) =>
        Task.FromResult(Result.Failure("noop"));
}

public sealed class NullRecipientResolver : INotificationRecipientResolver
{
    public Task<string?> ResolveAdministrativeRecipientAsync(
        int affectedEmployeeId,
        int departmentId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public Task<string?> ResolveTicketRecipientAsync(
        int? assignedToEmployeeId,
        int? assignedDepartmentId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}

public sealed class NoOpLeaveBalanceGenerator : ILeaveBalanceGenerator
{
    public Task GenerateForEmployeeAsync(
        int employeeId,
        int year,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task GenerateForAllEmployeesAsync(
        int year,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task GenerateForYearAsync(
        int year,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class NoOpEmployeeDocumentService : IEmployeeDocumentService
{
    public Task<Result<EmployeeDocumentDto>> CreateAsync(
        int employeeId,
        CreateEmployeeDocumentDto dto,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<EmployeeDocumentDto>.Failure("noop"));

    public Task<Result<EmployeeDocumentDto>> UpdateAsync(
        int employeeId,
        int id,
        UpdateEmployeeDocumentDto dto,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<EmployeeDocumentDto>.Failure("noop"));

    public Task<Result> DeleteAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> DeleteByEmployeeAsync(
        int employeeId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));
}

public sealed class NoOpJobVacancyService : IJobVacancyService
{
    public Task<Result<JobVacancyDto>> CreateAsync(
        CreateJobVacancyDto dto,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<JobVacancyDto>.Failure("noop"));

    public Task<Result<JobVacancyDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<JobVacancyDto>.Failure("noop"));

    public Task<Result<PagedResult<JobVacancyListDto>>> GetAllAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Result<PagedResult<JobVacancyListDto>>.Failure("noop"));

    public Task<Result<PagedResult<JobVacancyListDto>>> GetDeletedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Result<PagedResult<JobVacancyListDto>>.Failure("noop"));

    public Task<Result> UpdateAsync(
        int id,
        UpdateJobVacancyDto dto,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> RestoreAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> PublishAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure("noop"));

    public Task<Result> CloseAsync(
        int id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Succeeded("closed (noop)"));
}

public sealed class ThrowingIdentityService
    : MicroERP.Application.Features.Authorization.Auth.Interfaces.IdentityService
{
    private static Task<T> Throw<T>() =>
        throw new NotSupportedException(
            "IdentityService must not be called; test candidates are " +
            "pre-seeded with existing user accounts.");

    public Task<Result> RegisterAsync(RegisterDto dto) => Throw<Result>();

    public Task<Result<AuthResponseDto>> LoginAsync(LoginDto dto) =>
        Throw<Result<AuthResponseDto>>();

    public Task<Result<CurrentUserDto>> GetCurrentUserAsync(string userId) =>
        Throw<Result<CurrentUserDto>>();

    public Task<Result<CreateEmployeeUserResultDto>> CreateEmployeeUserAsync(
        CreateEmployeeUserDto dto) =>
        Throw<Result<CreateEmployeeUserResultDto>>();

    public Task<Result> DeleteUserAsync(string userId) =>
        Throw<Result>();

    public Task<Result> ActivateUserAsync(string userId) =>
        Throw<Result>();

    public Task<Result> DeactivateUserAsync(string userId) =>
        Throw<Result>();

    public Task<Result> UpdateEmployeeUserAsync(string userId, string? fullName) =>
        Throw<Result>();

    public Task<Result> ChangePasswordAsync(ChangePasswordDto dto) =>
        Throw<Result>();

    public Task<Result<ResetPasswordResultDto>> ResetPasswordAsync(string userId) =>
        Throw<Result<ResetPasswordResultDto>>();

    public Task<Result> ChangeEmailAsync(ChangeEmailDto dto) =>
        Throw<Result>();

    public Task<Result> LockUserAsync(string userId) =>
        Throw<Result>();

    public Task<Result> UnlockUserAsync(string userId) =>
        Throw<Result>();

    public Task<Result<PagedResult<UserListDto>>> GetUsersAsync(
        string? search,
        bool? isActive,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        Throw<Result<PagedResult<UserListDto>>>();

    public Task<Result<UserDetailDto>> GetUserByIdAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        Throw<Result<UserDetailDto>>();

    public Task<Result<CreateUserResultDto>> CreateUserAsync(
        CreateUserDto dto,
        CancellationToken cancellationToken = default) =>
        Throw<Result<CreateUserResultDto>>();

    public Task<Result> UpdateUserAsync(
        string userId,
        UpdateUserDto dto,
        CancellationToken cancellationToken = default) =>
        Throw<Result>();

    public Task<Result> ChangeUserNameAsync(
        string userId,
        ChangeUserNameDto dto,
        CancellationToken cancellationToken = default) =>
        Throw<Result>();
}
