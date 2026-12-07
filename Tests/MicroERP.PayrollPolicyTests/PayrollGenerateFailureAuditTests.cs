using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

// =========================================================
// P2 L2 + L4 focused coverage for Generate/Regenerate only.
//
// L2: unexpected technical exceptions (preflight and in-transaction)
//   roll back / leave no mutation audit, attempt a separate
//   Outcome=Failed audit, and rethrow the original exception.
//   Client-request cancellation is NOT recorded as Failed.
//
// L4: a failed Rejected-audit persistence attempt is logged and
//   never changes the controlled rejection Result/HTTP mapping.
// =========================================================
public sealed class PayrollGenerateFailureAuditTests : IDisposable
{
    private const int Year = 2027;

    private const int Month = 10;

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly ThrowingSuccessAuditService _audit;

    private readonly CapturingLogger<PayrollService> _logger;

    private readonly PayrollService _service;

    public PayrollGenerateFailureAuditTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-failure-audit-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        _audit = new ThrowingSuccessAuditService();
        _logger = new CapturingLogger<PayrollService>();

        _service = CreateService(_audit, _logger);
    }

    public void Dispose() => _context.Dispose();

    private PayrollService CreateService(
        IAuditService audit,
        ILogger<PayrollService>? logger) =>
        new(
            _context,
            new PayrollCalculator(),
            new AttendancePayrollCalculator(_context),
            new UnpaidLeavePayrollCalculator(_context),
            audit,
            new OvertimeCalculationService(_context),
            logger);

    // =========================================================
    // L2 - in-transaction unexpected exception
    // =========================================================

    [Fact]
    public async Task Generate_SuccessAuditThrows_WritesFailedAudit_AndRethrowsOriginal()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "l2-in-txn",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        var original = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.GeneratePayrollAsync(
                period.Id,
                CancellationToken.None));

        Assert.Equal(
            ThrowingSuccessAuditService.ForcedMessage,
            original.Message);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateFailedAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal("Generate", payload.GetProperty("Mode").GetString());
        Assert.Equal(
            "Failed",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Equal(
            typeof(InvalidOperationException).FullName,
            payload.GetProperty("ExceptionType").GetString());
        Assert.Equal(
            ThrowingSuccessAuditService.ForcedMessage,
            payload.GetProperty("ExceptionMessage").GetString());
        Assert.Equal("10/2027", payload.GetProperty("Period").GetString());

        // No success or rejected audit was recorded for this exception.
        Assert.DoesNotContain(
            _audit.Entries,
            e => e.Action == PayrollGenerationReasons.GenerateSuccessAction);
        Assert.DoesNotContain(
            _audit.Entries,
            e => e.Action == PayrollGenerationReasons.GenerateRejectedAction);

        // Audit-persistence failure must not mask the original exception.
        Assert.Empty(_logger.Errors);
    }

    // =========================================================
    // L2 - preflight (before any transaction) unexpected exception
    // =========================================================

    [Fact]
    public async Task Generate_PreflightQueryThrows_WritesFailedAudit_AndRethrowsOriginal()
    {
        // Disposing the context makes the phase-1 period query throw
        // before BeginTransaction - covering the preflight path.
        _context.Dispose();

        var original = await Assert.ThrowsAnyAsync<Exception>(
            () => _service.GeneratePayrollAsync(
                payrollPeriodId: 1,
                CancellationToken.None));

        Assert.False(original is OperationCanceledException);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateFailedAction,
            entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal("1", entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Failed",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Equal(
            "Generate",
            payload.GetProperty("Mode").GetString());
        Assert.False(
            string.IsNullOrWhiteSpace(
                payload.GetProperty("ExceptionType").GetString()));
        Assert.False(
            string.IsNullOrWhiteSpace(
                payload.GetProperty("ExceptionMessage").GetString()));

        // Period identity is unknown before the preflight read.
        Assert.True(
            !payload.TryGetProperty("Period", out var periodProp)
            || periodProp.ValueKind == JsonValueKind.Null);
    }

    // =========================================================
    // L2 - client-request cancellation is not a Failed operation
    // =========================================================

    [Fact]
    public async Task Generate_ClientCancelledRequest_DoesNotWriteFailedAudit()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "l2-cancel",
            withComponents: true,
            withBankAccount: true,
            basic: basic);

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _service.GeneratePayrollAsync(
                period.Id,
                cancellation.Token));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_logger.Errors);
    }

    // =========================================================
    // L4 - rejected-audit persistence failure is logged, Result kept
    // =========================================================

    [Fact]
    public async Task Generate_RejectedAuditPersistFails_LogsError_AndKeepsControlledRejection()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "l4-reject-log",
            withComponents: true,
            withBankAccount: false,
            basic: basic);

        var rejectingAudit = new RejectingAuditService();
        var logger = new CapturingLogger<PayrollService>();
        var service = CreateService(rejectingAudit, logger);

        var result = await service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        // Controlled rejection Result is unchanged.
        Assert.False(result.Success);
        Assert.Contains(
            "does not have an active primary bank account",
            result.Message);

        // The failed Rejected-audit write was attempted and logged.
        var attempt = Assert.Single(rejectingAudit.Attempts);
        Assert.Equal(
            PayrollGenerationReasons.GenerateRejectedAction,
            attempt);

        var error = Assert.Single(logger.Errors);
        Assert.Contains(
            period.Id.ToString(),
            error.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            PayrollGenerationReasons.GenerateRejectedAction,
            error.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            PayrollGenerationReasons.ModeName(
                PayrollGenerationMode.Generate),
            error.Message,
            StringComparison.Ordinal);
        Assert.NotNull(error.Exception);
        Assert.Equal(
            RejectingAuditService.ForcedMessage,
            error.Exception!.Message);

        // No Failed audit was written for a controlled rejection.
        Assert.DoesNotContain(
            rejectingAudit.Attempts,
            a => a == PayrollGenerationReasons.GenerateFailedAction);
    }

    // =========================================================
    // L4 - controlled rejection still writes Rejected when audit works
    // =========================================================

    [Fact]
    public async Task Generate_ControlledRejection_StillWritesRejectedAudit()
    {
        var basic = AddBasicComponent();
        AddOvertimeComponent();
        AddDefaultPayrollPolicy();

        var period = AddPeriod();
        AddEmployee(
            "l4-reject-ok",
            withComponents: true,
            withBankAccount: false,
            basic: basic);

        var result = await _service.GeneratePayrollAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);

        // ThrowingSuccessAuditService only throws on the success
        // action; Rejected is recorded normally.
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(
            PayrollGenerationReasons.GenerateRejectedAction,
            entry.Action);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Empty(_logger.Errors);
    }

    // =========================================================
    // Seeding (mirrors PayrollGenerateRegenerateP2Tests)
    // =========================================================

    private PayrollPeriod AddPeriod(
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = Year,
            Month = Month,
            Status = status,
            StartDate = new DateOnly(Year, Month, 1),
            EndDate = new DateOnly(Year, Month, 31),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private void AddDefaultPayrollPolicy()
    {
        _context.PayrollPolicys.Add(new PayrollPolicy
        {
            Name = "L2L4 Default",
            IsDefault = true,
            WorkingDays = 22,
            WorkingMinutesPerDay = 480,
            MonthlyFreeMinutes = 0,
        });

        _context.SaveChanges();
    }

    private SalaryComponent AddBasicComponent()
    {
        var component = new SalaryComponent
        {
            NameAr = "Basic Salary",
            NameEn = "Basic Salary",
            Code = SalaryComponentCodes.Basic,
            Type = SalaryComponentType.Basic,
            CalculationType = CalculationType.FixedAmount,
        };

        _context.SalaryComponents.Add(component);
        _context.SaveChanges();

        return component;
    }

    private void AddOvertimeComponent()
    {
        _context.SalaryComponents.Add(new SalaryComponent
        {
            NameAr = "Overtime",
            NameEn = "Overtime",
            Code = SalaryComponentCodes.Overtime,
            Type = SalaryComponentType.Allowance,
            CalculationType = CalculationType.FixedAmount,
        });

        _context.SaveChanges();
    }

    private void AddEmployee(
        string tag,
        bool withComponents,
        bool withBankAccount,
        SalaryComponent? basic)
    {
        var userId = $"failure-audit-{tag}";

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = new ApplicationUser
            {
                Id = userId,
                UserName = userId,
                FullName = userId,
            },
            Department = new Department
            {
                Code = $"FA-{tag}",
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        if (withBankAccount)
        {
            _context.EmployeeBankAccounts.Add(new EmployeeBankAccount
            {
                EmployeeId = employee.Id,
                BankName = "Test Bank",
                AccountNumber = $"ACC-{tag}",
                IsPrimary = true,
                IsActive = true,
            });
        }

        if (withComponents && basic is not null)
        {
            _context.EmployeeSalaryComponents.Add(new EmployeeSalaryComponent
            {
                EmployeeId = employee.Id,
                SalaryComponentId = basic.Id,
                EffectiveFrom = new DateOnly(2024, 1, 1),
                Amount = 10000m,
                IsActiveComponent = true,
            });
        }

        _context.SaveChanges();
    }

    private static JsonElement PayloadOf(AuditCall entry)
    {
        Assert.NotNull(entry.NewValues);

        using var document = JsonDocument.Parse(entry.NewValues!);

        return document.RootElement.Clone();
    }

    // =========================================================
    // Doubles
    // =========================================================

    private sealed record AuditCall(
        string Action,
        string EntityName,
        string? EntityId,
        string? NewValues);

    /// <summary>
    /// Records every audit call; throws only for success actions so
    /// the Generate/Regenerate mutation path hits an unexpected
    /// technical exception inside the transaction.
    /// </summary>
    private sealed class ThrowingSuccessAuditService : IAuditService
    {
        public const string ForcedMessage =
            "Simulated success-audit persistence failure.";

        public List<AuditCall> Entries { get; } = new();

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            Task.FromResult(Result<AuditLogDetailsDto>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            if (action == PayrollGenerationReasons.GenerateSuccessAction
                || action == PayrollGenerationReasons.RegenerateSuccessAction)
            {
                throw new InvalidOperationException(ForcedMessage);
            }

            Entries.Add(new AuditCall(
                action,
                entityName,
                entityId,
                newValues is null
                    ? null
                    : JsonSerializer.Serialize(newValues)));

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Always throws from LogAsync - used to prove L4 logging without
    /// changing the controlled rejection Result.
    /// </summary>
    private sealed class RejectingAuditService : IAuditService
    {
        public const string ForcedMessage =
            "Simulated rejected-audit persistence failure.";

        public List<string> Attempts { get; } = new();

        public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
            AuditLogFilterDto dto) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
            Task.FromResult(Result<AuditLogDetailsDto>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
            int employeeId,
            int pageNumber = 1,
            int pageSize = 20) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
            string userId,
            int pageNumber = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Result<PagedResult<AuditLogDto>>.Failure("not used"));

        public Task LogAsync(
            string action,
            string entityName,
            string? entityId = null,
            object? oldValues = null,
            object? newValues = null,
            CancellationToken cancellationToken = default)
        {
            Attempts.Add(action);
            throw new InvalidOperationException(ForcedMessage);
        }
    }

    private sealed record LoggedError(
        string Message,
        Exception? Exception);

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<LoggedError> Errors { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errors.Add(new LoggedError(
                    formatter(state, exception),
                    exception));
            }
        }
    }
}
