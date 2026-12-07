using System.Text.Json;
using AutoMapper;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Services;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.Validators;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Wave 2 input-boundary contract tests (F-002, F-011, F-012, F-013, F-035).
// Same ephemeral LocalDB fixture as EmployeeLoanCreateTests: CreateAsync
// runs an explicit transaction, which the InMemory provider cannot run.
// Joined to the same collection so xunit never runs two classes against
// the same database name in parallel.
[Collection("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanValidationTests
    : IClassFixture<EmployeeLoanCreateTestEnvironment>,
      IDisposable
{
    private readonly EmployeeLoanCreateHarness _harness;

    public EmployeeLoanValidationTests(
        EmployeeLoanCreateTestEnvironment environment)
    {
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }


    // =========================================================
    // F-011 - Create Notes / Title column length guards
    // =========================================================

    [Fact]
    public async Task Create_NotesOver1000_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        var dto = EmployeeLoanCreateHarness.MakeDto(
            employee.Id,
            title: "Notes Guard");

        dto.Notes = new string('N', 1001);

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains("1000", result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_NotesExactly1000_Succeeds()
    {
        var employee = _harness.AddEmployee();

        var dto = EmployeeLoanCreateHarness.MakeDto(
            employee.Id,
            title: "Notes Boundary");

        dto.Notes = new string('N', 1000);

        var result = await _harness.Service.CreateAsync(dto);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_TitleOver200_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: new string('T', 201)));

        Assert.False(result.Success);
        Assert.Contains("200", result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Update_TitleOver200_Rejected_LoanUnchanged()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.UpdateAsync(
            created.Id,
            new UpdateEmployeeLoanDto
            {
                Title = new string('T', 201),
            });

        Assert.False(result.Success);
        Assert.Contains("200", result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal(created.Title, persisted.Title);
    }

    [Fact]
    public async Task Update_NotesOver1000_Rejected_LoanUnchanged()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.UpdateAsync(
            created.Id,
            new UpdateEmployeeLoanDto
            {
                Notes = new string('N', 1001),
            });

        Assert.False(result.Success);
        Assert.Contains("1000", result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Null(persisted.Notes);
    }

    [Fact]
    public async Task Update_ValidTitleAndNotes_Succeeds()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.UpdateAsync(
            created.Id,
            new UpdateEmployeeLoanDto
            {
                Title = "Updated Loan Title",
                Notes = "updated notes",
            });

        Assert.True(result.Success, result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal("Updated Loan Title", persisted.Title);
        Assert.Equal("updated notes", persisted.Notes);
    }


    // =========================================================
    // F-012 - StartDate window [first day of current month .. today]
    // =========================================================

    [Fact]
    public async Task Create_DefaultStartDate_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        // A missing JSON field binds to DateOnly default (0001-01-01).
        var dto = EmployeeLoanCreateHarness.MakeDto(
            employee.Id,
            title: "Default Start");

        dto.StartDate = default;

        var result = await _harness.Service.CreateAsync(dto);

        Assert.False(result.Success);
        Assert.Contains(
            "first day of the current month",
            result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_OmittedStartDateJson_BindsDefault_AndIsRejected()
    {
        // Mirrors the ASP.NET Core / System.Text.Json web defaults: the
        // field is absent, StartDate binds to 0001-01-01, and the active
        // validator rejects it (rejected, never replaced with today).
        var json =
            "{" +
            "\"employeeId\":7," +
            "\"title\":\"Employee Loan\"," +
            "\"totalAmount\":1000," +
            "\"installmentAmount\":250," +
            "\"notes\":\"note\"" +
            "}";

        var dto = JsonSerializer.Deserialize<CreateEmployeeLoanDto>(
            json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(default, dto.StartDate);

        var validator = new CreateEmployeeLoanValidator();
        var validation = await validator.ValidateAsync(dto);

        Assert.False(validation.IsValid);
        Assert.Contains(
            validation.Errors,
            x => x.ErrorMessage.Contains(
                "first day of the current month",
                StringComparison.Ordinal));
    }

    [Fact]
    public async Task Create_StartDateBeforeCurrentMonth_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Past Start",
                startDate: FirstDayOfCurrentMonth.AddDays(-1)));

        Assert.False(result.Success);
        Assert.Contains(
            "first day of the current month",
            result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_StartDateFuture_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Future Start",
                startDate: Today.AddDays(1)));

        Assert.False(result.Success);
        Assert.Contains(
            "first day of the current month",
            result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_StartDateFirstDayOfCurrentMonth_Succeeds()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Month Start",
                startDate: FirstDayOfCurrentMonth));

        Assert.True(result.Success, result.Message);
        Assert.Equal(FirstDayOfCurrentMonth, result.Data!.StartDate);
        Assert.Equal(1, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_StartDateToday_Succeeds()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Today Start",
                startDate: Today));

        Assert.True(result.Success, result.Message);
        Assert.Equal(FirstDayOfCurrentMonth, result.Data!.StartDate);
        Assert.Equal(1, await LoanCountAsync(employee.Id));
    }


    // =========================================================
    // F-013 - Installment-count / overflow safeguards
    // =========================================================

    [Fact]
    public async Task Create_ExtremeRatio_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        // RT-10 contract equivalent: total=1e6, installment=0.0001.
        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Extreme Ratio",
                totalAmount: 1000000m,
                installmentAmount: 0.0001m));

        Assert.False(result.Success);
        Assert.Contains("0.01", result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_InstallmentCountOverIntMax_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        // ceil(30,000,000 / 0.01) = 3,000,000,000 > int.MaxValue.
        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Count Overflow",
                totalAmount: 30000000m,
                installmentAmount: 0.01m));

        Assert.False(result.Success);
        Assert.Contains(
            "Number of installments exceeds",
            result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_ScheduleBeyondYear9999_Rejected_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        // ceil(100,000 / 0.01) = 10,000,000 installments fits int but the
        // schedule end month would pass DateOnly year 9999.
        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Date Overflow",
                totalAmount: 100000m,
                installmentAmount: 0.01m));

        Assert.False(result.Success);
        Assert.Contains(
            "date range",
            result.Message);

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }

    [Fact]
    public async Task Create_NonPositiveInstallmentAmount_Rejected()
    {
        var employee = _harness.AddEmployee();

        foreach (var installmentAmount in new[] { 0m, -100m })
        {
            var result = await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    employee.Id,
                    title: "Non Positive Installment",
                    totalAmount: 1000m,
                    installmentAmount: installmentAmount));

            Assert.False(result.Success);
            Assert.Contains(
                "greater than zero",
                result.Message);
        }

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }


    // =========================================================
    // F-011 - Cancel / Suspend reason bounds (service logic, U6)
    // =========================================================

    [Fact]
    public async Task Cancel_ReasonOver1000_Rejected_LoanUnchanged()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.CancelAsync(
            created.Id,
            created.UserId,
            new string('R', 1001));

        Assert.False(result.Success);
        Assert.Contains("1000", result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal(LoanStatus.Active, persisted.Status);
    }

    [Fact]
    public async Task Cancel_ReasonExactly1000_Succeeds()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.CancelAsync(
            created.Id,
            created.UserId,
            new string('R', 1000));

        Assert.True(result.Success, result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal(LoanStatus.Cancelled, persisted.Status);
    }

    [Fact]
    public async Task Suspend_ReasonOver1000_Rejected_LoanUnchanged()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.SuspendAsync(
            created.Id,
            created.UserId,
            new string('R', 1001));

        Assert.False(result.Success);
        Assert.Contains("1000", result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal(LoanStatus.Active, persisted.Status);
    }

    [Fact]
    public async Task Suspend_ReasonExactly1000_Succeeds()
    {
        var created = await CreateLoanAsync();

        var result = await _harness.Service.SuspendAsync(
            created.Id,
            created.UserId,
            new string('R', 1000));

        Assert.True(result.Success, result.Message);

        var persisted = await PersistedLoanAsync(created.Id);
        Assert.Equal(LoanStatus.Suspended, persisted.Status);
    }


    // =========================================================
    // F-035 - audit failure rolls back the Create transaction
    // =========================================================

    [Fact]
    public async Task Create_AuditFailure_RollsBack_NoLoanPersisted()
    {
        var employee = _harness.AddEmployee();

        var mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<EmployeeLoanProfile>())
            .CreateMapper();

        var service = new EmployeeLoanService(
            _harness.Context,
            mapper,
            new ThrowingAuditService(),
            new CreateEmployeeLoanValidator(),
            new UpdateEmployeeLoanValidator(),
            new CreateEarlyRepaymentValidator());

        var dto = EmployeeLoanCreateHarness.MakeDto(
            employee.Id,
            title: "Atomic Audit Loan");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(dto));

        _harness.Context.ChangeTracker.Clear();

        Assert.Equal(0, await LoanCountAsync(employee.Id));
    }


    // =========================================================
    // Helpers
    // =========================================================

    private static DateOnly Today =>
        DateOnly.FromDateTime(DateTime.Today);

    private static DateOnly FirstDayOfCurrentMonth =>
        new(Today.Year, Today.Month, 1);

    private async Task<(int Id, string Title, string UserId)> CreateLoanAsync()
    {
        var employee = _harness.AddEmployee();

        var result = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "Validation Fixture Loan"));

        Assert.True(result.Success, result.Message);

        return (result.Data!.Id, result.Data.Title, employee.UserId);
    }

    private async Task<int> LoanCountAsync(int employeeId) =>
        await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .CountAsync(x => x.EmployeeId == employeeId);

    private async Task<EmployeeLoan> PersistedLoanAsync(int loanId)
    {
        _harness.Context.ChangeTracker.Clear();

        return await _harness.Context.EmployeeLoans
            .AsNoTracking()
            .SingleAsync(x => x.Id == loanId);
    }
}

public sealed class ThrowingAuditService : IAuditService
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
        throw new InvalidOperationException("Simulated audit failure.");
}
