using MicroERP.Application.Features.Employees.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class EmployeeLookupEligibilityTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly EmployeeService _service;

    public EmployeeLookupEligibilityTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"selfservice-lookup-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _service = new EmployeeService(
            _context,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!);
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


    // =========================================================
    // Eligibility filtering
    // =========================================================

    [Fact]
    public async Task ActiveEmployee_Returned()
    {
        var active = AddEmployee("u1", "Active User");

        var result = await _service.GetLookupAsync();

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Contains(
            result.Data!,
            x => x.Value == active.Id.ToString());
    }

    [Fact]
    public async Task InactiveEmployee_Excluded()
    {
        AddEmployee("u1", "Resigned User", isActive: false);

        var result = await _service.GetLookupAsync();

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task OnLeaveWithIsActiveTrue_Returned()
    {
        var onLeave = AddEmployee(
            "u1", "On Leave User",
            EmployeeStatus.OnLeave, isActive: true);

        var result = await _service.GetLookupAsync();

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Contains(
            result.Data!,
            x => x.Value == onLeave.Id.ToString());
    }

    [Fact]
    public async Task SoftDeletedEmployee_Excluded()
    {
        AddEmployee(
            "u1", "Deleted User",
            EmployeeStatus.Active, isActive: true, isDeleted: true);

        var result = await _service.GetLookupAsync();

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task InactiveEmployees_DoNotAffectResultCount()
    {
        AddEmployee("u1", "Active One");
        AddEmployee("u2", "Active Two");
        AddEmployee("u3", "Inactive One", isActive: false);
        AddEmployee("u4", "Inactive Two", isActive: false);
        AddEmployee("u5", "Inactive Three", isActive: false);

        var result = await _service.GetLookupAsync();

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data!.Count);
    }
}
