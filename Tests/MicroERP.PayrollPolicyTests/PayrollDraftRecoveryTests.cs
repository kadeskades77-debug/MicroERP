using System.Reflection;
using System.Text.Json;
using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.Payrolls.Services;
using MicroERP.Application.Features.Payrolls.Services.Calculators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Micro_ERP.Controllers.Payroll;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.PayrollPolicyTests;

// =========================================================
// P2 Stage 2 - Draft Recovery (status only, period wide).
//
// The ONLY transition under test is Draft -> Calculated, applied
// only to the Draft rows of the requested period:
//   * mixed statuses: Calculated / Approved / Paid never change,
//   * Closed period is rejected without any mutation,
//   * missing period is rejected without any mutation,
//   * no Draft rows => successful no-op (RecoveredCount = 0)
//     with NO success audit,
//   * success audit uses the exact action
//     "Recover Payroll Drafts" with period + RecoveredCount,
//   * rejected audits carry Outcome = "Rejected" and
//     Modified = false,
//   * PayrollItems and every financial value stay untouched,
//   * the endpoint carries the existing
//     HR.PayrollApproval.Reject policy on a route-only POST.
//
// InMemory is deliberately used for the rule assertions only:
// its ignored transactions never roll anything back. The
// "success audit failure rolls the status flip back" rule is
// proved on real LocalDB by
// MicroERP.ConcurrencyTests.PayrollDraftRecoveryRollbackTests.
// =========================================================
public sealed class PayrollDraftRecoveryTests : IDisposable
{
    private const int Year = 2026;

    private const int Month = 10;

    private const string AuditAction = "Recover Payroll Drafts";

    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly RecordingAuditService _audit;

    private readonly PayrollService _service;

    public PayrollDraftRecoveryTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"payroll-recover-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        _audit = new RecordingAuditService();

        _service = new PayrollService(
            _context,
            new PayrollCalculator(),
            new AttendancePayrollCalculator(_context),
            new UnpaidLeavePayrollCalculator(_context),
            _audit,
            new OvertimeCalculationService(_context));
    }

    public void Dispose() => _context.Dispose();

    // =========================================================
    // 1. All Draft records become Calculated
    // =========================================================

    [Fact]
    public async Task Recover_AllDrafts_BecomeCalculated_AndReturnsRecoveredCount()
    {
        var period = AddPeriod();

        for (var i = 0; i < 3; i++)
        {
            AddExistingPayroll(
                period,
                AddEmployee($"draft-{i}"),
                PayrollStatus.Draft,
                netSalary: 1000m + i);
        }

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, result.Data);
        Assert.Contains("Recovered: 3", result.Message);

        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(3, payrolls.Count);
        Assert.All(
            payrolls,
            x => Assert.Equal(PayrollStatus.Calculated, x.Status));
    }

    // =========================================================
    // 2. Mixed statuses: only Draft changes
    // =========================================================

    [Fact]
    public async Task Recover_MixedStatuses_OnlyDraftChanges_OthersUntouched()
    {
        var period = AddPeriod();

        var draft = AddExistingPayroll(
            period,
            AddEmployee("mix-draft"),
            PayrollStatus.Draft,
            netSalary: 1111m);

        var calculated = AddExistingPayroll(
            period,
            AddEmployee("mix-calc"),
            PayrollStatus.Calculated,
            netSalary: 2222m);

        var approved = AddExistingPayroll(
            period,
            AddEmployee("mix-appr"),
            PayrollStatus.Approved,
            netSalary: 3333m);

        var paid = AddExistingPayroll(
            period,
            AddEmployee("mix-paid"),
            PayrollStatus.Paid,
            netSalary: 4444m);

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data);

        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(4, payrolls.Count);

        Assert.Equal(
            PayrollStatus.Calculated,
            payrolls.Single(x => x.Id == draft.Id).Status);
        Assert.Equal(
            PayrollStatus.Calculated,
            payrolls.Single(x => x.Id == calculated.Id).Status);
        Assert.Equal(
            PayrollStatus.Approved,
            payrolls.Single(x => x.Id == approved.Id).Status);
        Assert.Equal(
            PayrollStatus.Paid,
            payrolls.Single(x => x.Id == paid.Id).Status);

        // Financial values of the untouched rows stay identical.
        Assert.Equal(2222m, payrolls.Single(x => x.Id == calculated.Id).NetSalary);
        Assert.Equal(3333m, payrolls.Single(x => x.Id == approved.Id).NetSalary);
        Assert.Equal(4444m, payrolls.Single(x => x.Id == paid.Id).NetSalary);
    }

    // =========================================================
    // 3. Closed period: rejected, no mutation, rejected audit
    // =========================================================

    [Fact]
    public async Task Recover_ClosedPeriod_IsRejected_NoMutations_AndRejectedAuditModifiedFalse()
    {
        var period = AddPeriod(PayrollPeriodStatus.Closed);

        AddExistingPayroll(
            period,
            AddEmployee("closed-1"),
            PayrollStatus.Draft,
            netSalary: 5555m);

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("Payroll period is closed.", result.Message);

        // No payroll record changed.
        var payroll = Assert.Single(ReadPayrolls(period.Id));
        Assert.Equal(PayrollStatus.Draft, payroll.Status);
        Assert.Equal(5555m, payroll.NetSalary);

        // Rejected-attempt audit: exact action, Rejected outcome,
        // Modified = false.
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction, entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Contains(
            "closed",
            payload.GetProperty("Reason").GetString());
        Assert.Equal(
            "10/2026",
            payload.GetProperty("Period").GetString());
    }

    // =========================================================
    // 4. Missing period: rejected, no mutation anywhere
    // =========================================================

    [Fact]
    public async Task Recover_MissingPeriod_IsRejected_NoMutations_AndAuditIdentifiesRequestedPeriod()
    {
        // An unrelated open period with a Draft row must not be
        // touched by a request for a different (missing) period.
        var unrelated = AddPeriod();
        AddExistingPayroll(
            unrelated,
            AddEmployee("unrelated"),
            PayrollStatus.Draft,
            netSalary: 6666m);

        const int missingPeriodId = 999999;

        var result = await _service.RecoverDraftsAsync(
            missingPeriodId,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("Payroll period was not found.", result.Message);

        var untouched = Assert.Single(ReadPayrolls(unrelated.Id));
        Assert.Equal(PayrollStatus.Draft, untouched.Status);
        Assert.Equal(6666m, untouched.NetSalary);

        // The audit identifies the requested period id even though
        // no period entity exists.
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction, entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(missingPeriodId.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Rejected",
            payload.GetProperty("Outcome").GetString());
        Assert.False(payload.GetProperty("Modified").GetBoolean());
        Assert.Contains(
            "not found",
            payload.GetProperty("Reason").GetString());
        Assert.Equal(
            JsonValueKind.Null,
            payload.GetProperty("Period").ValueKind);
    }

    // =========================================================
    // 5. No Draft records: successful no-op, no audit at all
    // =========================================================

    [Fact]
    public async Task Recover_NoDraftRecords_ReturnsSuccessZero_AndWritesNoAudit()
    {
        var period = AddPeriod();

        AddExistingPayroll(
            period,
            AddEmployee("noop-calc"),
            PayrollStatus.Calculated,
            netSalary: 7777m);

        AddExistingPayroll(
            period,
            AddEmployee("noop-appr"),
            PayrollStatus.Approved,
            netSalary: 8888m);

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, result.Data);

        // No record changed...
        var payrolls = ReadPayrolls(period.Id);
        Assert.Equal(2, payrolls.Count);
        Assert.Equal(
            PayrollStatus.Calculated,
            payrolls.Single(x => x.NetSalary == 7777m).Status);
        Assert.Equal(
            PayrollStatus.Approved,
            payrolls.Single(x => x.NetSalary == 8888m).Status);

        // ...and NO audit record: not a success audit, not a
        // misleading "recovery happened" record of any kind.
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Recover_PeriodWithoutPayrolls_ReturnsSuccessZero_AndWritesNoAudit()
    {
        var period = AddPeriod();

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, result.Data);
        Assert.Empty(_audit.Entries);
    }

    // =========================================================
    // 6. Success audit: exact action, period, RecoveredCount
    // =========================================================

    [Fact]
    public async Task Recover_SuccessAudit_UsesExactActionName_AndPeriodAndCount()
    {
        var period = AddPeriod();

        AddExistingPayroll(
            period,
            AddEmployee("audit-1"),
            PayrollStatus.Draft,
            netSalary: 1000m);

        AddExistingPayroll(
            period,
            AddEmployee("audit-2"),
            PayrollStatus.Draft,
            netSalary: 2000m);

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Data);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal("Recover Payroll Drafts", entry.Action);
        Assert.Equal(AuditAction, entry.Action);
        Assert.Equal("PayrollPeriod", entry.EntityName);
        Assert.Equal(period.Id.ToString(), entry.EntityId);

        var payload = PayloadOf(entry);
        Assert.Equal(
            "Success",
            payload.GetProperty("Outcome").GetString());
        Assert.Equal(
            2,
            payload.GetProperty("RecoveredCount").GetInt32());
        Assert.Equal(
            "10/2026",
            payload.GetProperty("Period").GetString());

        // newValues carries the POST state, exactly like
        // RejectPeriodAsync (oldValues had Draft, newValues has
        // Calculated).
        Assert.Equal(
            (int)PayrollStatus.Calculated,
            payload.GetProperty("Status").GetInt32());
    }

    // =========================================================
    // 7. PayrollItems and all financial values remain unchanged
    // =========================================================

    [Fact]
    public async Task Recover_PayrollItemsAndFinancialValues_RemainUnchanged()
    {
        var period = AddPeriod();

        var draft = AddExistingPayroll(
            period,
            AddEmployee("integrity"),
            PayrollStatus.Draft,
            netSalary: 4500m);

        var before = ReadPayrolls(period.Id).Single();

        var beforeItemIds = before.PayrollItems
            .Select(x => x.Id)
            .OrderBy(x => x)
            .ToList();

        var beforeItemAmounts = before.PayrollItems
            .Select(x => x.Amount)
            .OrderBy(x => x)
            .ToList();

        var result = await _service.RecoverDraftsAsync(
            period.Id,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data);

        var after = ReadPayrolls(period.Id).Single();

        // Same row (never recreated), only the status changed.
        Assert.Equal(draft.Id, after.Id);
        Assert.Equal(PayrollStatus.Draft, before.Status);
        Assert.Equal(PayrollStatus.Calculated, after.Status);

        // Every financial value is byte-for-byte identical.
        Assert.Equal(before.GrossSalary, after.GrossSalary);
        Assert.Equal(before.NetSalary, after.NetSalary);
        Assert.Equal(before.TotalAllowances, after.TotalAllowances);
        Assert.Equal(before.TotalDeductions, after.TotalDeductions);
        Assert.Equal(before.BankName, after.BankName);
        Assert.Equal(
            before.BankAccountNumber,
            after.BankAccountNumber);
        Assert.Equal(4500m, after.NetSalary);

        // PayrollItems: same ids, same count, same amounts.
        Assert.Equal(2, after.PayrollItems.Count);
        Assert.Equal(
            beforeItemIds,
            after.PayrollItems
                .Select(x => x.Id)
                .OrderBy(x => x)
                .ToList());
        Assert.Equal(
            beforeItemAmounts,
            after.PayrollItems
                .Select(x => x.Amount)
                .OrderBy(x => x)
                .ToList());
    }

    // =========================================================
    // 8. Endpoint authorization: the EXISTING Reject policy on a
    // route-only POST - no new permission, no Request DTO.
    // =========================================================

    [Fact]
    public void RecoverDrafts_Endpoint_CarriesRejectPolicy_OnRouteOnlyPost()
    {
        var method = typeof(PayrollController)
            .GetMethod("RecoverDrafts");

        Assert.NotNull(method);

        // Existing permission, enforced the existing way.
        var authorize = Assert.Single(
            method!.GetCustomAttributes(
                    typeof(AuthorizeAttribute),
                    true)
                .Cast<AuthorizeAttribute>());

        Assert.Equal(
            HRPermissions.PayrollApproval.Reject,
            authorize.Policy);

        // Class-level [Authorize] still applies (authenticated).
        Assert.Single(
            typeof(PayrollController).GetCustomAttributes(
                    typeof(AuthorizeAttribute),
                    true)
                .Cast<AuthorizeAttribute>());

        // Dedicated explicit POST with the period id in the route.
        var post = Assert.Single(
            method.GetCustomAttributes(
                    typeof(HttpPostAttribute),
                    true)
                .Cast<HttpPostAttribute>());

        Assert.Equal("{periodId:int}/recoverDrafts", post.Template);

        // Route parameter only - no Request DTO, no body binding.
        var parameters = method.GetParameters();
        Assert.Equal(2, parameters.Length);
        Assert.Equal(typeof(int), parameters[0].ParameterType);
        Assert.Equal(
            typeof(CancellationToken),
            parameters[1].ParameterType);
        Assert.Null(
            parameters[0].GetCustomAttribute<FromBodyAttribute>());
    }

    // =========================================================
    // Seeding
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

    private Employee AddEmployee(string tag)
    {
        var userId = $"recover-{tag}-{Guid.NewGuid():N}";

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
                Code = $"REC-{Guid.NewGuid():N}"[..12],
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private Payroll AddExistingPayroll(
        PayrollPeriod period,
        Employee employee,
        PayrollStatus status,
        decimal netSalary)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            Status = status,
            GrossSalary = netSalary,
            TotalAllowances = 300m,
            TotalDeductions = 200m,
            NetSalary = netSalary,
            BankName = "Test Bank",
            BankAccountNumber = $"ACC-{employee.Id}",
        };

        for (var i = 0; i < 2; i++)
        {
            payroll.PayrollItems.Add(new PayrollItem
            {
                ItemName = $"Seeded Item {i + 1}",
                Amount = 150m - (i * 50m),
                Type = SalaryComponentType.Deduction,
                Source = PayrollItemSource.SalaryComponent,
            });
        }

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    private List<Payroll> ReadPayrolls(int periodId) =>
        _context.Payrolls
            .AsNoTracking()
            .Include(x => x.PayrollItems)
            .Where(x => x.PayrollPeriodId == periodId)
            .ToList();

    private static JsonElement PayloadOf(AuditCall entry)
    {
        Assert.NotNull(entry.NewValues);

        using var document = JsonDocument.Parse(entry.NewValues!);

        return document.RootElement.Clone();
    }

    // =========================================================
    // Capturing audit double - records every LogAsync call
    // including the serialized payload (exactly what AuditService
    // persists).
    // =========================================================
    private sealed record AuditCall(
        string Action,
        string EntityName,
        string? EntityId,
        string? NewValues);

    private sealed class RecordingAuditService : IAuditService
    {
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
}
