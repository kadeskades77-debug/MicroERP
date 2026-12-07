using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Services;
using MicroERP.Application.Features.Leaves.LeavePolicies.Validators;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MicroERP.LeavePolicyTests;

public sealed class LeaveBalanceGeneratorTests : IDisposable
{
    private const int Year = 2026;

    private readonly ApplicationDbContext _context;
    private readonly LeavePolicyService _policyService;
    private readonly LeaveBalanceGeneratorService _generator;

    public LeaveBalanceGeneratorTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"leave-generator-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        // Remove HasData-sourced seed policies so each test controls the
        // exact policy set (same pattern as LeavePolicyServiceTests).
        _context.LeavePolicies.RemoveRange(
            _context.LeavePolicies.ToList());
        _context.SaveChanges();

        _policyService = new LeavePolicyService(
            _context,
            new CreateLeavePolicyDtoValidator(),
            new UpdateLeavePolicyDtoValidator());

        _generator = new LeaveBalanceGeneratorService(
            _context,
            _policyService,
            new LeaveBalanceGenerationLock(),
            NullLogger<LeaveBalanceGeneratorService>.Instance);
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

    private LeavePolicy AddPolicy(
        LeaveType leaveType,
        decimal daysPerMonth,
        int maximumDaysPerYear,
        bool requiresBalance = true,
        bool isActive = true)
    {
        var policy = new LeavePolicy
        {
            LeaveType = leaveType,
            DaysPerMonth = daysPerMonth,
            MaximumDaysPerYear = maximumDaysPerYear,
            RequiresBalance = requiresBalance
        };

        _context.LeavePolicies.Add(policy);
        _context.SaveChanges();

        // Audit rules force IsActive = true on insert, so apply an
        // intended inactive flag after the row exists.
        if (!isActive)
        {
            policy.IsActive = false;
            _context.SaveChanges();
        }

        return policy;
    }

    private Employee AddEmployee(
        string userId,
        DateTime hireDate,
        bool isActive = true)
    {
        var department = new Department
        {
            Code = "DEPT-" + userId,
            NameAr = "Department",
            NameEn = "Department"
        };

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = "Employee " + userId
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = hireDate,
            UserId = userId,
            User = user,
            Department = department,
            Status = EmployeeStatus.Active,
            IsActive = isActive
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        if (!isActive)
        {
            employee.IsActive = false;
            _context.SaveChanges();
        }

        return employee;
    }

    private EmployeeLeaveBalance AddBalance(
        int employeeId,
        LeaveType leaveType,
        int totalDays,
        int usedDays = 0)
    {
        var balance = new EmployeeLeaveBalance
        {
            EmployeeId = employeeId,
            Year = Year,
            LeaveType = leaveType,
            TotalDays = totalDays,
            UsedDays = usedDays
        };

        _context.EmployeeLeaveBalances.Add(balance);
        _context.SaveChanges();

        return balance;
    }

    private EmployeeLeaveBalance Single(
        int employeeId,
        LeaveType leaveType)
    {
        return _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Single(x =>
                x.EmployeeId == employeeId &&
                x.Year == Year &&
                x.LeaveType == leaveType);
    }


    // =========================================================
    // Q4 + Q5: proration regression (semantics frozen)
    // =========================================================

    [Fact]
    public async Task Generate_HireYearAnnual_UsesMonthInclusiveRemainingMonths_AwayFromZero()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        var employee = AddEmployee("emp-apr", new DateTime(2026, 4, 15));

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Annual);

        // remainingMonths = 12 - 4 + 1 = 9; 9 * 2.5 = 22.5 -> 23
        Assert.Equal(23, balance.TotalDays);
        Assert.Equal(0, balance.UsedDays);
    }

    [Fact]
    public async Task Generate_HireYearAnnual_RoundsHalfAwayFromZero()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        var employee = AddEmployee("emp-oct", new DateTime(2026, 10, 1));

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Annual);

        // remainingMonths = 12 - 10 + 1 = 3; 3 * 2.5 = 7.5 -> 8
        Assert.Equal(8, balance.TotalDays);
    }

    [Fact]
    public async Task Generate_HireYearAnnual_ClampsToMaximumDaysPerYear()
    {
        AddPolicy(LeaveType.Annual, 5m, 20);
        var employee = AddEmployee("emp-jan", new DateTime(2026, 1, 1));

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Annual);

        // remainingMonths = 12; 12 * 5 = 60 -> clamped to 20
        Assert.Equal(20, balance.TotalDays);
    }

    [Fact]
    public async Task Generate_HireYearSick_UsesSickDaysPerMonth()
    {
        AddPolicy(LeaveType.Sick, 2m, 22);
        var employee = AddEmployee("emp-jul", new DateTime(2026, 7, 1));

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Sick);

        // remainingMonths = 12 - 7 + 1 = 6; 6 * 2 = 12
        Assert.Equal(12, balance.TotalDays);
    }

    [Fact]
    public async Task Generate_HireYearEmergency_GetsFullAnnualEntitlement_NotProrated()
    {
        AddPolicy(LeaveType.Emergency, 0m, 10);
        var employee = AddEmployee("emp-jun", new DateTime(2026, 6, 1));

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Emergency);

        // Emergency is never prorated: full MaximumDaysPerYear.
        Assert.Equal(10, balance.TotalDays);
    }

    [Fact]
    public async Task Generate_PriorYearHire_GetsFullMaximumDaysPerYear()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddPolicy(LeaveType.Sick, 2m, 22);
        AddPolicy(LeaveType.Emergency, 0m, 10);
        var employee = AddEmployee("emp-2024", new DateTime(2024, 3, 1));

        await _generator.GenerateForYearAsync(Year);

        Assert.Equal(30, Single(employee.Id, LeaveType.Annual).TotalDays);
        Assert.Equal(22, Single(employee.Id, LeaveType.Sick).TotalDays);
        Assert.Equal(10, Single(employee.Id, LeaveType.Emergency).TotalDays);
    }

    [Fact]
    public async Task Generate_HireDateAfterYear_CreatesNoRows()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddEmployee("emp-2027", new DateTime(2027, 1, 1));

        await _generator.GenerateForYearAsync(Year);

        Assert.Empty(
            _context.EmployeeLeaveBalances
                .AsNoTracking()
                .ToList());
    }

    [Fact]
    public async Task Generate_SkipsPoliciesWithoutRequiresBalance()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddPolicy(LeaveType.Unpaid, 0m, 0, requiresBalance: false);
        var employee = AddEmployee("emp-req", new DateTime(2024, 1, 1));

        await _generator.GenerateForYearAsync(Year);

        var rows = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Where(x => x.EmployeeId == employee.Id)
            .ToList();

        var row = Assert.Single(rows);
        Assert.Equal(LeaveType.Annual, row.LeaveType);
    }


    // =========================================================
    // Q6 + Q10: gate removed, idempotent reruns, rows untouched
    // =========================================================

    [Fact]
    public async Task GenerateForYearAsync_RunTwice_DoesNotDuplicateRows()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddPolicy(LeaveType.Sick, 2m, 22);
        AddPolicy(LeaveType.Emergency, 0m, 10);
        AddEmployee("emp-a", new DateTime(2024, 1, 1));
        AddEmployee("emp-b", new DateTime(2025, 5, 1));

        await _generator.GenerateForYearAsync(Year);
        var afterFirst = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Count();

        await _generator.GenerateForYearAsync(Year);
        var afterSecond = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Count();

        Assert.Equal(6, afterFirst);
        Assert.Equal(afterFirst, afterSecond);
    }

    [Fact]
    public async Task GenerateForYearAsync_NoYearGate_ExistingRowDoesNotBlockOtherEmployeesOrMissingRows()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddPolicy(LeaveType.Sick, 2m, 22);

        var employeeA = AddEmployee("emp-gate-a", new DateTime(2024, 1, 1));
        var employeeB = AddEmployee("emp-gate-b", new DateTime(2024, 1, 1));

        // Pre-existing partial row for A only (the old year-level gate
        // would have skipped the whole run because of this row).
        AddBalance(employeeA.Id, LeaveType.Annual, totalDays: 77);

        await _generator.GenerateForYearAsync(Year);

        // B receives both rows even though A already had one.
        Assert.Equal(30, Single(employeeB.Id, LeaveType.Annual).TotalDays);
        Assert.Equal(22, Single(employeeB.Id, LeaveType.Sick).TotalDays);

        // A's missing Sick row is filled while the existing row is kept
        // as-is (never modified).
        var annualA = Single(employeeA.Id, LeaveType.Annual);
        Assert.Equal(77, annualA.TotalDays);
        Assert.Equal(22, Single(employeeA.Id, LeaveType.Sick).TotalDays);
    }

    [Fact]
    public async Task GenerateForYearAsync_NeverModifiesExistingRows_UsagePreserved()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        var employee = AddEmployee("emp-used", new DateTime(2024, 1, 1));

        AddBalance(employee.Id, LeaveType.Annual, totalDays: 30, usedDays: 7);

        await _generator.GenerateForYearAsync(Year);

        var balance = Single(employee.Id, LeaveType.Annual);
        Assert.Equal(30, balance.TotalDays);
        Assert.Equal(7, balance.UsedDays);
        Assert.Single(
            _context.EmployeeLeaveBalances
                .AsNoTracking()
                .Where(x => x.EmployeeId == employee.Id));
    }

    [Fact]
    public async Task GenerateForYearAsync_RerunAfterPartialRun_FillsMissingRows()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30);
        AddPolicy(LeaveType.Sick, 2m, 22);
        var employee = AddEmployee("emp-partial", new DateTime(2024, 1, 1));

        // Simulate an interrupted run: only Annual was persisted.
        AddBalance(employee.Id, LeaveType.Annual, totalDays: 30);

        await _generator.GenerateForYearAsync(Year);
        await _generator.GenerateForYearAsync(Year);

        Assert.Equal(2,
            _context.EmployeeLeaveBalances
                .AsNoTracking()
                .Count(x => x.EmployeeId == employee.Id));
        Assert.Equal(22, Single(employee.Id, LeaveType.Sick).TotalDays);
    }


    // =========================================================
    // Q15: active-policy typed read drives generation
    // =========================================================

    [Fact]
    public async Task Generate_InactivePolicy_ProducesNoBalance()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30, isActive: true);
        AddPolicy(LeaveType.Emergency, 0m, 10, isActive: false);
        var employee = AddEmployee("emp-inactive", new DateTime(2024, 1, 1));

        await _generator.GenerateForYearAsync(Year);

        var rows = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Where(x => x.EmployeeId == employee.Id)
            .ToList();

        var row = Assert.Single(rows);
        Assert.Equal(LeaveType.Annual, row.LeaveType);
    }

    [Fact]
    public async Task GetActiveForGenerationAsync_ReturnsOnlyActivePolicies_GetAllUnchanged()
    {
        AddPolicy(LeaveType.Annual, 2.5m, 30, isActive: true);
        AddPolicy(LeaveType.Emergency, 0m, 10, isActive: false);

        var active = await _policyService.GetActiveForGenerationAsync();

        Assert.True(active.Success, active.Message);
        var activeRow = Assert.Single(active.Data!);
        Assert.Equal("Annual", activeRow.LeaveType);
        Assert.True(activeRow.IsActive);

        // GetAllAsync keeps its original unfiltered contract.
        var all = await _policyService.GetAllAsync();

        Assert.True(all.Success, all.Message);
        Assert.Equal(2, all.Data!.Count);
    }


    // =========================================================
    // Q11: in-process lock behaviour
    // =========================================================

    [Fact]
    public async Task GenerationLock_SecondAcquirerWaitsUntilReleased()
    {
        var gate = new LeaveBalanceGenerationLock();

        var first = await gate.AcquireAsync();

        var secondTask = gate.AcquireAsync();
        await Task.Delay(100);

        Assert.False(secondTask.IsCompleted);

        first.Dispose();

        using var second = await secondTask.WaitAsync(
            TimeSpan.FromSeconds(5));

        Assert.NotNull(second);
    }
}
