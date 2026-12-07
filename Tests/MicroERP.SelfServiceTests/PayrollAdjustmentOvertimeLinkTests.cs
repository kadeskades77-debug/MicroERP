using System.Reflection;
using AutoMapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Application.Features.Payrolls.Adjustments.Services;
using MicroERP.Application.Features.Payrolls.Adjustments.Validators;
using MicroERP.Application.Features.Payrolls.SalaryComponents.Services;
using MicroERP.Domin.Entities.EmployeeAttendance;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// P3-B - Post-paid overtime linkage.
//
// A linked PayrollAdjustment (SourceOvertimeId) carries an approved
// EmployeeOvertime into a LATER payroll period after the original
// payroll was already Paid. Covers: server-derived fields, the
// eleven eligibility rules, the duplicate pre-check plus the
// unique-index race translation, create auditing, linked
// update/delete rules, and IsPaid staying false until the target
// payroll is paid.
// =========================================================
public sealed class PayrollAdjustmentOvertimeLinkTests : IDisposable
{
    private readonly DbContextOptions<ApplicationDbContext> _options;

    private readonly ApplicationDbContext _context;

    private readonly IMapper _mapper;

    private readonly CapturingAuditService _audit;

    private readonly PayrollAdjustmentService _service;

    public PayrollAdjustmentOvertimeLinkTests()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(
                $"selfservice-adjlink-{Guid.NewGuid()}")
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(_options);

        _mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollAdjustmentProfile>())
            .CreateMapper();

        _audit = new CapturingAuditService();

        _service = new PayrollAdjustmentService(
            _context,
            _mapper,
            _audit,
            new CreatePayrollAdjustmentForAllEmployeesValidator());
    }

    public void Dispose() => _context.Dispose();


    // =========================================================
    // Setup
    // =========================================================

    private sealed record LinkSetup(
        Employee Employee,
        PayrollPeriod OriginalPeriod,
        PayrollPeriod TargetPeriod,
        SalaryComponent OvertimeComponent,
        EmployeeOvertime Overtime,
        Payroll OriginalPayroll);

    private SalaryComponent AddOvertimeComponent()
    {
        var component = new SalaryComponent
        {
            NameAr = "Overtime",
            NameEn = "Overtime",
            Code = SalaryComponentCodes.Overtime,
            Type = SalaryComponentType.Allowance,
            CalculationType = CalculationType.FixedAmount,
        };

        _context.SalaryComponents.Add(component);
        _context.SaveChanges();

        return component;
    }

    private PayrollPeriod AddPeriod(
        int year,
        int month,
        int startDay,
        int endDay,
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = status,
            StartDate = new DateOnly(year, month, startDay),
            EndDate = new DateOnly(year, month, endDay),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private Employee AddEmployee(string tag)
    {
        var userId = $"adjlink-{tag}";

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
                Code = $"ADJL-{tag}",
                NameAr = tag,
                NameEn = tag,
            },
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private EmployeeOvertime AddOvertime(
        Employee employee,
        DateTime start,
        decimal amount,
        OvertimeStatus status = OvertimeStatus.Approved,
        bool isPaid = false,
        int? payrollItemId = null)
    {
        var overtime = new EmployeeOvertime
        {
            EmployeeId = employee.Id,
            StartDateTime = start,
            EndDateTime = start.AddHours(1),
            TotalMinutes = 60,
            HourlyRate = amount,
            Multiplier = 1.0m,
            Amount = amount,
            Type = OvertimeType.Normal,
            Status = status,
            Source = OvertimeSource.Manual,
            IsPaid = isPaid,
            PayrollItemId = payrollItemId,
        };

        _context.EmployeeOvertimes.Add(overtime);
        _context.SaveChanges();

        return overtime;
    }

    private Payroll AddPayroll(
        Employee employee,
        PayrollPeriod period,
        PayrollStatus status)
    {
        var payroll = new Payroll
        {
            EmployeeId = employee.Id,
            PayrollPeriodId = period.Id,
            GrossSalary = 10000m,
            TotalAllowances = 0m,
            TotalOvertime = 0m,
            TotalDeductions = 0m,
            NetSalary = 10000m,
            Status = status,
        };

        _context.Payrolls.Add(payroll);
        _context.SaveChanges();

        return payroll;
    }

    // Happy path: October overtime, original October payroll Paid,
    // November target period Open, no target payroll yet.
    private LinkSetup SeedHappyPath(
        DateTime? overtimeStart = null,
        decimal amount = 300m)
    {
        var component = AddOvertimeComponent();

        var original = AddPeriod(2026, 10, 1, 31);
        var target = AddPeriod(2026, 11, 1, 30);

        var employee = AddEmployee(
            $"seed-{Guid.NewGuid():N}".Substring(0, 20));

        var overtime = AddOvertime(
            employee,
            overtimeStart ?? new DateTime(2026, 10, 15, 22, 0, 0),
            amount);

        var originalPayroll = AddPayroll(
            employee,
            original,
            PayrollStatus.Paid);

        return new LinkSetup(
            employee,
            original,
            target,
            component,
            overtime,
            originalPayroll);
    }

    private static CreatePayrollAdjustmentDto MakeLinkedDto(
        LinkSetup setup)
    {
        return new CreatePayrollAdjustmentDto
        {
            EmployeeId = setup.Employee.Id,
            PayrollPeriodId = setup.TargetPeriod.Id,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = string.Empty,
            Notes = "P3-B carry",
            Amount = setup.Overtime.Amount,
            SourceOvertimeId = setup.Overtime.Id,
        };
    }

    private PayrollAdjustment? ReadAdjustment(int id) =>
        _context.PayrollAdjustments
            .AsNoTracking()
            .FirstOrDefault(x => x.Id == id);

    private EmployeeOvertime ReadOvertime(int id) =>
        _context.EmployeeOvertimes
            .AsNoTracking()
            .Single(x => x.Id == id);


    // =========================================================
    // Valid linked creation with server-derived values
    // =========================================================

    [Fact]
    public async Task LinkedCreate_DerivesServerFields_AndPersists()
    {
        var setup = SeedHappyPath();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        var stored = ReadAdjustment(result.Data!.Id);

        Assert.NotNull(stored);
        Assert.Equal(setup.Employee.Id, stored!.EmployeeId);
        Assert.Equal(setup.TargetPeriod.Id, stored.PayrollPeriodId);
        Assert.Equal(setup.OvertimeComponent.Id, stored.SalaryComponentId);
        Assert.Equal(AdjustmentType.Bonus, stored.Type);
        Assert.Equal(setup.Overtime.Amount, stored.Amount);
        Assert.Equal(setup.Overtime.Id, stored.SourceOvertimeId);
        Assert.False(stored.IsApplied);
        Assert.Equal(
            $"Overtime - {setup.Overtime.StartDateTime:yyyy-MM-dd}",
            stored.Title);
        Assert.Equal("P3-B carry", stored.Notes);

        // Created before the target payroll was ever paid.
        Assert.False(ReadOvertime(setup.Overtime.Id).IsPaid);

        var audit = Assert.Single(
            _audit.Calls,
            x =>
                x.Action == "Create" &&
                x.EntityName == "PayrollAdjustment" &&
                x.EntityId == stored.Id.ToString());

        Assert.Contains(
            $"\"SourceOvertimeId\":{setup.Overtime.Id}",
            audit.NewValuesJson);
    }


    // =========================================================
    // Eligibility rejections (1)-(11)
    // =========================================================

    [Fact]
    public async Task LinkedCreate_OvertimeMissing_Rejected()
    {
        var setup = SeedHappyPath();

        var dto = MakeLinkedDto(setup);
        dto.SourceOvertimeId = 999999;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OvertimeNotApproved_Rejected()
    {
        var setup = SeedHappyPath();

        setup.Overtime.Status = OvertimeStatus.Pending;
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("approved", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OvertimeAmountZero_Rejected()
    {
        var setup = SeedHappyPath(amount: 0m);

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("greater than zero", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OvertimeAlreadyPaid_Rejected()
    {
        var setup = SeedHappyPath();

        setup.Overtime.IsPaid = true;
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("already been paid", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OvertimeAlreadyInPayroll_Rejected()
    {
        var setup = SeedHappyPath();

        setup.Overtime.PayrollItemId = 12345;
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("already included in a payroll", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_DuplicateClaim_PreCheckRejected()
    {
        var setup = SeedHappyPath();

        _context.PayrollAdjustments.Add(new PayrollAdjustment
        {
            EmployeeId = setup.Employee.Id,
            PayrollPeriodId = setup.TargetPeriod.Id,
            Type = AdjustmentType.Bonus,
            Title = "Existing claim",
            Amount = setup.Overtime.Amount,
            IsApplied = false,
            SourceOvertimeId = setup.Overtime.Id,
        });
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("already exists", result.Message);
        Assert.Equal(1, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OriginalPeriodNotIdentifiable_Rejected()
    {
        var setup = SeedHappyPath();

        // September has no payroll period, so rule (7) fails.
        var stray = AddOvertime(
            setup.Employee,
            new DateTime(2026, 9, 15, 22, 0, 0),
            150m);

        var dto = MakeLinkedDto(setup);
        dto.SourceOvertimeId = stray.Id;
        dto.Amount = stray.Amount;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(
            "original payroll period",
            result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_OriginalPayrollNotPaid_Rejected()
    {
        var setup = SeedHappyPath();

        setup.OriginalPayroll.Status = PayrollStatus.Calculated;
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("must be Paid", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TargetPeriodMissing_Rejected()
    {
        var setup = SeedHappyPath();

        var dto = MakeLinkedDto(setup);
        dto.PayrollPeriodId = 999999;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Payroll period not found", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TargetPeriodClosed_Rejected()
    {
        var setup = SeedHappyPath();

        setup.TargetPeriod.Status = PayrollPeriodStatus.Closed;
        _context.SaveChanges();

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("closed payroll period", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TargetPeriodNotStrictlyAfterOriginal_Rejected()
    {
        var setup = SeedHappyPath();

        // Targeting the original period itself fails rule (10).
        var dto = MakeLinkedDto(setup);
        dto.PayrollPeriodId = setup.OriginalPeriod.Id;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("strictly", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Theory]
    [InlineData(PayrollStatus.Draft)]
    [InlineData(PayrollStatus.Approved)]
    [InlineData(PayrollStatus.Paid)]
    public async Task LinkedCreate_TargetPayrollWrongStatus_Rejected(
        PayrollStatus status)
    {
        var setup = SeedHappyPath();

        AddPayroll(setup.Employee, setup.TargetPeriod, status);

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Calculated", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TargetPayrollCalculated_Accepted()
    {
        var setup = SeedHappyPath();

        AddPayroll(setup.Employee, setup.TargetPeriod, PayrollStatus.Calculated);

        var result = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, _context.PayrollAdjustments.Count());
    }


    // =========================================================
    // Server-derived fields: mismatches are rejected
    // =========================================================

    [Fact]
    public async Task LinkedCreate_EmployeeMismatch_Rejected()
    {
        var setup = SeedHappyPath();

        var other = AddEmployee("other");

        var dto = MakeLinkedDto(setup);
        dto.EmployeeId = other.Id;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("does not match", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TypeMismatch_Rejected()
    {
        var setup = SeedHappyPath();

        var dto = MakeLinkedDto(setup);
        dto.Type = AdjustmentType.Deduction;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Bonus", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_AmountMismatch_Rejected()
    {
        var setup = SeedHappyPath();

        var dto = MakeLinkedDto(setup);
        dto.Amount = setup.Overtime.Amount - 1m;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("must match", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_SalaryComponentMismatch_Rejected()
    {
        var setup = SeedHappyPath();

        var otherComponent = new SalaryComponent
        {
            NameAr = "Other",
            NameEn = "Other",
            Code = "OTHER_COMPONENT",
            Type = SalaryComponentType.Allowance,
            CalculationType = CalculationType.FixedAmount,
        };
        _context.SalaryComponents.Add(otherComponent);
        _context.SaveChanges();

        var dto = MakeLinkedDto(setup);
        dto.SalaryComponentId = otherComponent.Id;

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("OVERTIME", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }

    [Fact]
    public async Task LinkedCreate_TitleMismatch_Rejected()
    {
        var setup = SeedHappyPath();

        var dto = MakeLinkedDto(setup);
        dto.Title = "Something else";

        var result = await _service.CreateAsync(dto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Title", result.Message);
        Assert.Equal(0, _context.PayrollAdjustments.Count());
    }


    // =========================================================
    // Unique-index race translation
    // =========================================================

    [Fact]
    public async Task UniqueIndexRace_ConcurrentClaim_ReturnsDeterministicFailure()
    {
        var setup = SeedHappyPath();
        var dto = MakeLinkedDto(setup);

        using var sibling = new ApplicationDbContext(_options);

        var raceContext = new RaceSimulationApplicationDbContext(
            _options,
            failuresRemaining: 1,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated duplicate key violation",
                    SimulatedSqlException.DuplicateKey(2627)),
            onFailure: () =>
            {
                // The "concurrent writer" commits its claim while our
                // save would have run.
                sibling.PayrollAdjustments.Add(new PayrollAdjustment
                {
                    EmployeeId = setup.Employee.Id,
                    PayrollPeriodId = setup.TargetPeriod.Id,
                    Type = AdjustmentType.Bonus,
                    Title = "Overtime - 2026-10-15",
                    Amount = setup.Overtime.Amount,
                    IsApplied = false,
                    SourceOvertimeId = setup.Overtime.Id,
                });

                return sibling.SaveChangesAsync();
            });

        var service = new PayrollAdjustmentService(
            raceContext,
            _mapper,
            _audit,
            new CreatePayrollAdjustmentForAllEmployeesValidator());

        var result = await service.CreateAsync(
            dto,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("already exists", result.Message);

        Assert.Equal(
            1,
            _context.PayrollAdjustments
                .AsNoTracking()
                .Count(x => x.SourceOvertimeId == setup.Overtime.Id));
    }

    [Fact]
    public async Task UniqueIndexRace_RowStillMissing_Rethrows()
    {
        var setup = SeedHappyPath();
        var dto = MakeLinkedDto(setup);

        var raceContext = new RaceSimulationApplicationDbContext(
            _options,
            failuresRemaining: 1,
            exceptionFactory: () =>
                new DbUpdateException(
                    "Simulated store failure",
                    SimulatedSqlException.DuplicateKey(2601)));

        var service = new PayrollAdjustmentService(
            raceContext,
            _mapper,
            _audit,
            new CreatePayrollAdjustmentForAllEmployeesValidator());

        await Assert.ThrowsAsync<DbUpdateException>(
            () => service.CreateAsync(dto, CancellationToken.None));

        // Nothing was persisted and no audit claim was made.
        Assert.Equal(
            0,
            _context.PayrollAdjustments
                .AsNoTracking()
                .Count(x => x.SourceOvertimeId == setup.Overtime.Id));
        Assert.DoesNotContain(_audit.Calls, x => x.Action == "Create");
    }


    // =========================================================
    // Ordinary (non-linked) creation audit
    // =========================================================

    [Fact]
    public async Task OrdinaryCreate_IsAudited()
    {
        var setup = SeedHappyPath();

        var dto = new CreatePayrollAdjustmentDto
        {
            EmployeeId = setup.Employee.Id,
            PayrollPeriodId = setup.TargetPeriod.Id,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = "Ordinary bonus",
            Notes = null,
            Amount = 100m,
            SourceOvertimeId = null,
        };

        var result = await _service.CreateAsync(
            dto,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.Single(
            _audit.Calls,
            x =>
                x.Action == "Create" &&
                x.EntityName == "PayrollAdjustment" &&
                x.EntityId == result.Data!.Id.ToString());
    }

    [Fact]
    public async Task BatchCreate_IsAudited()
    {
        var setup = SeedHappyPath();

        var batchDto = new CreatePayrollAdjustmentForAllEmployeesDto
        {
            PayrollPeriodId = setup.TargetPeriod.Id,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = "Batch bonus",
            Notes = null,
            Amount = 50m,
            TargetingMode = PayrollAdjustmentTargetingMode.SelectedEmployees,
            EmployeeIds = new List<int> { setup.Employee.Id },
        };

        var result = await _service.CreateBatchAsync(
            batchDto,
            CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, result.Data!.CreatedCount);

        var audit = Assert.Single(
            _audit.Calls,
            x =>
                x.Action == "Create" &&
                x.EntityName == "PayrollAdjustment" &&
                x.EntityId == null);

        Assert.Contains("\"Batch\":true", audit.NewValuesJson);
        Assert.Contains(
            $"\"CreatedCount\":{1}",
            audit.NewValuesJson);
    }


    // =========================================================
    // Update rules: Amount immutable, Title/Notes editable
    // =========================================================

    [Fact]
    public async Task LinkedUpdate_AmountChange_Rejected_AndUnchanged()
    {
        var setup = SeedHappyPath();

        var created = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(created.Success, created.Message);

        var result = await _service.UpdateAsync(
            created.Data!.Id,
            new UpdatePayrollAdjustmentDto
            {
                Amount = setup.Overtime.Amount + 50m,
            },
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("cannot be changed", result.Message);
        Assert.Equal(
            setup.Overtime.Amount,
            ReadAdjustment(created.Data.Id)!.Amount);
    }

    [Fact]
    public async Task LinkedUpdate_TitleAndNotes_Editable()
    {
        var setup = SeedHappyPath();

        var created = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(created.Success, created.Message);

        var result = await _service.UpdateAsync(
            created.Data!.Id,
            new UpdatePayrollAdjustmentDto
            {
                Title = "Edited title",
                Notes = "Edited notes",
            },
            CancellationToken.None);

        Assert.True(result.Success, result.Message);

        var stored = ReadAdjustment(created.Data.Id);
        Assert.Equal("Edited title", stored!.Title);
        Assert.Equal("Edited notes", stored.Notes);
        Assert.Equal(setup.Overtime.Amount, stored.Amount);
    }


    // =========================================================
    // Delete rules: unapplied allowed + audited + claim released,
    // applied rejected
    // =========================================================

    [Fact]
    public async Task LinkedDelete_Unapplied_ReleasesClaim_AndAudited()
    {
        var setup = SeedHappyPath();

        var created = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(created.Success, created.Message);

        var delete = await _service.DeleteAsync(
            created.Data!.Id,
            CancellationToken.None);

        Assert.True(delete.Success, delete.Message);

        Assert.Single(
            _audit.Calls,
            x =>
                x.Action == "Delete" &&
                x.EntityName == "PayrollAdjustment" &&
                x.EntityId == created.Data.Id.ToString());

        // The unique claim is released, so a fresh valid adjustment
        // for the same overtime can be created again.
        var recreated = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(recreated.Success, recreated.Message);
        Assert.Equal(
            1,
            _context.PayrollAdjustments
                .AsNoTracking()
                .Count(x => x.SourceOvertimeId == setup.Overtime.Id));
    }

    [Fact]
    public async Task LinkedDelete_Applied_Rejected()
    {
        var setup = SeedHappyPath();

        var created = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(created.Success, created.Message);

        var createdId = created.Data!.Id;

        var tracked = _context.PayrollAdjustments
            .Single(x => x.Id == createdId);
        tracked.IsApplied = true;
        _context.SaveChanges();

        var delete = await _service.DeleteAsync(
            createdId,
            CancellationToken.None);

        Assert.False(delete.Success);
        Assert.Contains("cannot be deleted", delete.Message);
        Assert.Equal(
            1,
            _context.PayrollAdjustments
                .AsNoTracking()
                .Count(x => x.SourceOvertimeId == setup.Overtime.Id));
    }


    // =========================================================
    // IsPaid only flips when the target payroll is paid
    // (payment-side assertions live in PayrollPolicyTests)
    // =========================================================

    [Fact]
    public async Task LinkedCreate_LeavesOvertimeUnpaid_UntilTargetPayment()
    {
        var setup = SeedHappyPath();

        var created = await _service.CreateAsync(
            MakeLinkedDto(setup),
            CancellationToken.None);

        Assert.True(created.Success, created.Message);

        Assert.False(ReadOvertime(setup.Overtime.Id).IsPaid);
    }


    // =========================================================
    // Race-simulation doubles (same technique as
    // MicroERP.CarryForwardTests - reflection over non-public
    // SqlException members, no database involved).
    // =========================================================

    private static class SimulatedSqlException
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

        public static SqlException DuplicateKey(int number)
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
                BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic,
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
                _ctor = type.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public |
                        BindingFlags.NonPublic,
                    binder: null,
                    types: parameterTypes,
                    modifiers: null)
                    ?? throw new InvalidOperationException(
                        $"Non-public constructor not found on {type.FullName}.");
            }

            public T Invoke(object?[] arguments) =>
                (T)_ctor.Invoke(arguments)!;
        }
    }

    private sealed class RaceSimulationApplicationDbContext
        : ApplicationDbContext
    {
        private readonly Func<Exception> _exceptionFactory;

        private readonly Func<Task>? _onFailure;

        private int _failuresRemaining;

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
            if (_failuresRemaining > 0)
            {
                _failuresRemaining--;

                if (_onFailure != null)
                {
                    await _onFailure();
                }

                throw _exceptionFactory();
            }

            return await base.SaveChangesAsync(cancellationToken);
        }
    }
}
