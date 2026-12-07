using AutoMapper;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Application.Features.Payrolls.Adjustments.Services;
using MicroERP.Application.Features.Payrolls.Adjustments.Validators;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class PayrollAdjustmentCreateEligibilityTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly IMapper _mapper;
    private readonly PayrollAdjustmentService _service;

    public PayrollAdjustmentCreateEligibilityTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-adjcreate-{Guid.NewGuid()}")
            // CreateAsync opens a transaction; InMemory ignores it
            // (same pattern as PayrollAdjustmentOvertimeLinkTests).
            .ConfigureWarnings(x =>
                x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(options);

        _mapper = new MapperConfiguration(
                cfg => cfg.AddProfile<PayrollAdjustmentProfile>())
            .CreateMapper();

        _service = new PayrollAdjustmentService(
            _context,
            _mapper,
            new CapturingAuditService(),
            new CreatePayrollAdjustmentForAllEmployeesValidator());
    }

    public void Dispose()
    {
        _context.Dispose();
    }


    // =========================================================
    // Helpers
    // =========================================================

    private Employee AddEmployee(
        string userId,
        string fullName,
        EmployeeStatus status = EmployeeStatus.Active,
        bool isActive = true,
        bool isDeleted = false)
    {
        var department = new Department
        {
            Code = "DEPT-" + userId,
            NameAr = "Department",
            NameEn = "Department",
        };

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = fullName,
            FullName = fullName,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            Department = department,
            Status = status,
            IsActive = isActive,
            IsDeleted = isDeleted,
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        // Audit rules force IsActive = true / IsDeleted = false on insert,
        // so apply the intended flags after the row exists.
        if (!isActive || isDeleted)
        {
            employee.IsActive = isActive;
            employee.IsDeleted = isDeleted;
            _context.SaveChanges();
        }

        return employee;
    }

    private PayrollPeriod AddPeriod(
        int year = 2026,
        int month = 10,
        PayrollPeriodStatus status = PayrollPeriodStatus.Open)
    {
        var period = new PayrollPeriod
        {
            Year = year,
            Month = month,
            Status = status,
            StartDate = new DateOnly(year, month, 1),
            EndDate = new DateOnly(year, month, 28),
        };

        _context.PayrollPeriods.Add(period);
        _context.SaveChanges();

        return period;
    }

    private static CreatePayrollAdjustmentDto MakeDto(
        int employeeId,
        int periodId)
    {
        return new CreatePayrollAdjustmentDto
        {
            EmployeeId = employeeId,
            PayrollPeriodId = periodId,
            SalaryComponentId = null,
            Type = AdjustmentType.Bonus,
            Title = "Create Bonus",
            Notes = null,
            Amount = 250m,
        };
    }

    private int AdjustmentCount()
    {
        return _context.PayrollAdjustments.Count();
    }


    // =========================================================
    // Eligibility enforcement
    // =========================================================

    [Fact]
    public async Task ActiveEmployee_Accepted_AndAdjustmentPersisted()
    {
        var active = AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var result = await _service.CreateAsync(
            MakeDto(active.Id, period.Id),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, AdjustmentCount());
    }

    [Fact]
    public async Task OnLeaveWithIsActiveTrue_Accepted()
    {
        var onLeave = AddEmployee(
            "u1", "On Leave User",
            EmployeeStatus.OnLeave, isActive: true);
        var period = AddPeriod();

        var result = await _service.CreateAsync(
            MakeDto(onLeave.Id, period.Id),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(1, AdjustmentCount());
    }

    [Fact]
    public async Task InactiveEmployee_Rejected_NoAdjustmentPersisted()
    {
        var inactive = AddEmployee(
            "u1", "Resigned User",
            EmployeeStatus.Resigned, isActive: false);
        var period = AddPeriod();

        var result = await _service.CreateAsync(
            MakeDto(inactive.Id, period.Id),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("not eligible", result.Message);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task SoftDeletedEmployee_Rejected_NoAdjustmentPersisted()
    {
        var deleted = AddEmployee(
            "u1", "Deleted User",
            EmployeeStatus.Active, isActive: true, isDeleted: true);
        var period = AddPeriod();

        var result = await _service.CreateAsync(
            MakeDto(deleted.Id, period.Id),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }

    [Fact]
    public async Task MissingEmployee_Rejected_NoAdjustmentPersisted()
    {
        AddEmployee("u1", "Active User");
        var period = AddPeriod();

        var result = await _service.CreateAsync(
            MakeDto(99999, period.Id),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(0, AdjustmentCount());
    }
}
