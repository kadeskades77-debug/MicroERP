using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.DTOs;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Services;
using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Policies;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.LeavePolicyTests;

public sealed class EmployeeLeaveBalanceServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly EmployeeLeaveBalanceService _service;

    public EmployeeLeaveBalanceServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"leave-balance-manual-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        // Remove HasData-sourced seed policies so each test controls the
        // exact policy set (same pattern as LeavePolicyServiceTests).
        _context.LeavePolicies.RemoveRange(
            _context.LeavePolicies.ToList());
        _context.SaveChanges();

        _service = new EmployeeLeaveBalanceService(
            _context,
            new EmployeeLeaveBalanceQueries(_context));
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

    private void AddPolicy(
        LeaveType leaveType,
        decimal daysPerMonth = 0m,
        int maximumDaysPerYear = 0,
        bool requiresBalance = false,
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
    }

    private Employee AddEmployee(string userId)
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
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            Department = department,
            Status = EmployeeStatus.Active
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee;
    }

    private static CreateLeaveBalanceDto NewDto(
        int year,
        LeaveType leaveType,
        int totalDays)
    {
        return new CreateLeaveBalanceDto
        {
            Year = year,
            LeaveType = leaveType,
            TotalDays = totalDays
        };
    }


    // =========================================================
    // Q1: manual creation validates the applicable leave policy
    // =========================================================

    [Fact]
    public async Task Create_MissingPolicy_Fails()
    {
        var employee = AddEmployee("emp-nopolicy");

        var result = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Annual, totalDays: 15));

        Assert.False(result.Success);
        Assert.Contains("Leave policy not found", result.Message);
        Assert.Empty(_context.EmployeeLeaveBalances.AsNoTracking().ToList());
    }

    [Fact]
    public async Task Create_WithPolicy_Succeeds_AndKeepsHrEnteredTotalDays()
    {
        AddPolicy(
            LeaveType.Annual,
            daysPerMonth: 2.5m,
            maximumDaysPerYear: 30,
            requiresBalance: true);

        var employee = AddEmployee("emp-annual");

        var result = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Annual, totalDays: 15));

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);
        Assert.Equal(15, result.Data!.TotalDays);

        var stored = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Single(x => x.EmployeeId == employee.Id);

        // HR-entered TotalDays is stored as-is; no entitlement
        // recomputation (30 from the policy) happens on this path.
        Assert.Equal(15, stored.TotalDays);
        Assert.Equal(0, stored.UsedDays);
        Assert.Equal(2026, stored.Year);
        Assert.Equal(LeaveType.Annual, stored.LeaveType);
    }

    [Fact]
    public async Task Create_Unpaid_WithPolicy_Succeeds()
    {
        // Existence check only: Unpaid is not blocked beyond it.
        AddPolicy(LeaveType.Unpaid, requiresBalance: false);

        var employee = AddEmployee("emp-unpaid");

        var result = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Unpaid, totalDays: 5));

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, result.Data!.TotalDays);
    }

    [Fact]
    public async Task Create_SpecialType_WithPolicy_Succeeds()
    {
        AddPolicy(LeaveType.Marriage, requiresBalance: false);

        var employee = AddEmployee("emp-marriage");

        var result = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Marriage, totalDays: 3));

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, result.Data!.TotalDays);
    }

    [Fact]
    public async Task Create_WithInactivePolicy_Succeeds_ExistenceCheckOnly()
    {
        AddPolicy(
            LeaveType.Annual,
            daysPerMonth: 2.5m,
            maximumDaysPerYear: 30,
            requiresBalance: true,
            isActive: false);

        var employee = AddEmployee("emp-inactive-policy");

        var result = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Annual, totalDays: 12));

        Assert.True(result.Success, result.Message);
        Assert.Equal(12, result.Data!.TotalDays);
    }

    [Fact]
    public async Task Create_Duplicate_Fails()
    {
        AddPolicy(
            LeaveType.Annual,
            daysPerMonth: 2.5m,
            maximumDaysPerYear: 30,
            requiresBalance: true);

        var employee = AddEmployee("emp-dup");

        var first = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Annual, totalDays: 15));

        Assert.True(first.Success, first.Message);

        var second = await _service.CreateAsync(
            employee.Id,
            NewDto(2026, LeaveType.Annual, totalDays: 20));

        Assert.False(second.Success);
        Assert.Contains("already exists", second.Message);
        Assert.Single(
            _context.EmployeeLeaveBalances
                .AsNoTracking()
                .Where(x => x.EmployeeId == employee.Id));
    }


    // =========================================================
    // Q8: deletion guard - usage history can never be deleted
    // =========================================================

    [Fact]
    public async Task Delete_UsedDaysZero_Succeeds()
    {
        var employee = AddEmployee("emp-del-zero");

        var balance = new EmployeeLeaveBalance
        {
            EmployeeId = employee.Id,
            Year = 2026,
            LeaveType = LeaveType.Annual,
            TotalDays = 30,
            UsedDays = 0
        };

        _context.EmployeeLeaveBalances.Add(balance);
        _context.SaveChanges();

        var result = await _service.DeleteAsync(balance.Id);

        Assert.True(result.Success, result.Message);
        Assert.Empty(_context.EmployeeLeaveBalances.AsNoTracking().ToList());
    }

    [Fact]
    public async Task Delete_UsedDaysPositive_Fails_AndPreservesRow()
    {
        var employee = AddEmployee("emp-del-used");

        var balance = new EmployeeLeaveBalance
        {
            EmployeeId = employee.Id,
            Year = 2026,
            LeaveType = LeaveType.Annual,
            TotalDays = 30,
            UsedDays = 5
        };

        _context.EmployeeLeaveBalances.Add(balance);
        _context.SaveChanges();

        var result = await _service.DeleteAsync(balance.Id);

        Assert.False(result.Success);
        Assert.Contains("usage history", result.Message);

        var stored = _context.EmployeeLeaveBalances
            .AsNoTracking()
            .Single(x => x.Id == balance.Id);

        // Row and usage are preserved untouched.
        Assert.Equal(5, stored.UsedDays);
        Assert.Equal(30, stored.TotalDays);
    }

    [Fact]
    public async Task Delete_UnknownId_Fails()
    {
        var result = await _service.DeleteAsync(999999);

        Assert.False(result.Success);
        Assert.Contains("not found", result.Message);
    }
}
