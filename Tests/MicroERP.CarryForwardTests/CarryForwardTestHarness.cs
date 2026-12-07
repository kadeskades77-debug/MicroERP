using System.Reflection;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Interfaces;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MicroERP.CarryForwardTests;

/// <summary>
/// Q7 (Agent 1): shared InMemory harness for the carry-forward tests.
/// InMemory throws on BeginTransactionAsync unless the
/// TransactionIgnoredWarning is ignored (same pattern as
/// SpecialLeaveTestHarness) because ApproveAsync and BulkApproveAsync
/// both open a transaction.
/// </summary>
internal sealed class CarryForwardTestHarness : IDisposable
{
    public DbContextOptions<ApplicationDbContext> Options { get; }

    public ApplicationDbContext Context { get; }

    public RecordingAuditService AuditService { get; }

    public LeaveCarryForwardQueries Queries { get; }

    public ILeaveCarryForwardService Service { get; }

    public LeaveCarryForwardGenerator Generator { get; }

    public CarryForwardTestHarness()
    {
        Options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"carry-forward-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        Context = new ApplicationDbContext(Options);

        AuditService = new RecordingAuditService();

        Queries = new LeaveCarryForwardQueries(Context);

        Service = new LeaveCarryForwardService(
            Context,
            Queries,
            AuditService);

        Generator = new LeaveCarryForwardGenerator(Context);
    }

    public void Dispose()
    {
        Context.Dispose();
    }

    public static DateOnly Today =>
        DateOnly.FromDateTime(DateTime.UtcNow.Date);

    public int SeedEmployee(string tag)
    {
        var user = new ApplicationUser
        {
            Id = $"cf-user-{tag}",
            UserName = $"cf-user-{tag}",
            FullName = $"Employee {tag}"
        };

        var department = new Department
        {
            Code = $"CF-{tag}",
            NameAr = "القسم",
            NameEn = "Carry Forward Dept"
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            Status = EmployeeStatus.Active,
            User = user,
            UserId = user.Id,
            Department = department
        };

        Context.Employees.Add(employee);
        Context.SaveChanges();

        return employee.Id;
    }

    public EmployeeLeaveCarryForward SeedRow(
        int employeeId,
        LeaveType leaveType = LeaveType.Annual,
        int sourceYear = 2025,
        int eligibleDays = 10,
        CarryForwardStatus status = CarryForwardStatus.Pending,
        DateOnly? validFrom = null,
        DateOnly? validTo = null,
        int consumedDays = 0,
        int expiredDays = 0)
    {
        var row = new EmployeeLeaveCarryForward
        {
            EmployeeId = employeeId,
            LeaveType = leaveType,
            SourceYear = sourceYear,
            EligibleDays = eligibleDays,
            Status = status,
            ValidFrom = validFrom ?? new DateOnly(2026, 1, 1),
            ValidTo = validTo ?? Today.AddDays(30),
            ConsumedDays = consumedDays,
            ExpiredDays = expiredDays
        };

        Context.EmployeeLeaveCarryForwards.Add(row);
        Context.SaveChanges();

        return row;
    }

    public EmployeeLeaveCarryForward Reload(int id)
    {
        return Context.EmployeeLeaveCarryForwards
            .AsNoTracking()
            .Single(x => x.Id == id);
    }
}


/// <summary>
/// Records every audit write so tests can assert Approve/Reject are
/// audited. Read members are never called by the carry-forward service.
/// </summary>
internal sealed class RecordingAuditService : IAuditService
{
    public List<(string Action, string EntityName, string? EntityId)>
        Entries { get; } = new();

    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default)
    {
        Entries.Add((action, entityName, entityId));
        return Task.CompletedTask;
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto)
    {
        throw new NotSupportedException();
    }

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id)
    {
        throw new NotSupportedException();
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20)
    {
        throw new NotSupportedException();
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }
}


/// <summary>
/// Builds the SqlException instances that the generator's duplicate-key
/// filter walks for (error numbers 2601/2627). Everything here is
/// reflection over non-public members — no SQL Server connection, no
/// database.
/// </summary>
internal static class SimulatedSqlException
{
    private static readonly CtorInfo<SqlError> ErrorCtor = new(
        typeof(SqlError),
        new[]
        {
            typeof(int), typeof(byte), typeof(byte), typeof(string),
            typeof(string), typeof(string), typeof(int), typeof(Exception)
        });

    private static readonly CtorInfo<SqlException> ExceptionCtor = new(
        typeof(SqlException),
        new[]
        {
            typeof(string), typeof(SqlErrorCollection),
            typeof(Exception), typeof(Guid)
        });

    public static SqlException DuplicateKey(int number = 2601)
    {
        var error = ErrorCtor.Invoke(new object?[]
        {
            number,
            (byte)1,
            (byte)1,
            "server",
            "Simulated SQL Server duplicate key error",
            "procedure",
            1,
            null
        });

        var collection = (SqlErrorCollection)Activator.CreateInstance(
            typeof(SqlErrorCollection),
            nonPublic: true)!;

        var add = typeof(SqlErrorCollection).GetMethod(
            "Add",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            types: new[] { typeof(SqlError) },
            modifiers: null)!;

        add.Invoke(collection, new object[] { error });

        return ExceptionCtor.Invoke(new object?[]
        {
            "Simulated SQL Server duplicate key error",
            collection,
            null,
            Guid.Empty
        });
    }

    private sealed class CtorInfo<T>
    {
        private readonly ConstructorInfo _ctor;

        public CtorInfo(Type type, Type[] parameterTypes)
        {
            var ctor = type.GetConstructor(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                types: parameterTypes,
                modifiers: null);

            if (ctor == null)
                throw new InvalidOperationException(
                    $"Non-public constructor not found on {type.FullName}.");

            _ctor = ctor;
        }

        public T Invoke(object?[] arguments)
        {
            return (T)_ctor.Invoke(arguments)!;
        }
    }
}


/// <summary>
/// Simulates SQL Server save failures (duplicate-key races) against the
/// InMemory store so the generator's catch/retry/rethrow branches are
/// exercised without a real database. SaveChangesAsync throws before
/// anything reaches the store; <paramref name="onFailure"/> runs first so
/// a test can commit a "concurrent writer" row through a sibling context
/// sharing the same store.
/// </summary>
internal sealed class RaceSimulationApplicationDbContext
    : ApplicationDbContext
{
    private readonly Func<Exception> _exceptionFactory;
    private readonly Func<Task>? _onFailure;
    private int _failuresRemaining;

    public int SaveAttempts { get; private set; }

    public RaceSimulationApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        int failuresRemaining,
        Func<Exception> exceptionFactory,
        Func<Task>? onFailure = null)
        : base(options)
    {
        _failuresRemaining = failuresRemaining;
        _exceptionFactory = exceptionFactory;
        _onFailure = onFailure;
    }

    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        SaveAttempts++;

        if (_failuresRemaining > 0)
        {
            _failuresRemaining--;

            if (_onFailure != null)
                await _onFailure();

            throw _exceptionFactory();
        }

        return await base.SaveChangesAsync(cancellationToken);
    }
}
