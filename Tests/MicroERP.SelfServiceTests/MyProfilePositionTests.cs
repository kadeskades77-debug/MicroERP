using MicroERP.Application.Common.Mappings;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// My Profile PositionName regression: GetByUserIdAsync must Include Position
/// so ToDto can project Position?.NameEn. Without the Include the navigation
/// is null for freshly materialized rows and PositionName is always null in
/// the /my-employee/profile response. ChangeTracker.Clear() runs before each
/// query so EF cannot satisfy the navigation via tracked-entity relationship
/// fixup (which would hide the missing Include).
/// </summary>
public sealed class MyProfilePositionTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly EmployeeQueries _queries;

    public MyProfilePositionTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"my-profile-position-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
        _queries = new EmployeeQueries(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // =========================================================
    // Seed helpers
    // =========================================================

    private Department AddDepartment(string code)
    {
        var department = new Department
        {
            Code = code,
            NameAr = code,
            NameEn = code,
        };

        _context.Departments.Add(department);
        _context.SaveChanges();

        return department;
    }

    private Position AddPosition(string code)
    {
        var position = new Position
        {
            Code = code,
            NameAr = $"{code}-ar",
            NameEn = $"{code}-en",
        };

        _context.Positions.Add(position);
        _context.SaveChanges();

        return position;
    }

    private Employee AddEmployee(
        string userId,
        Department department,
        Position? position = null)
    {
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = userId,
            FullName = userId,
        };

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 10000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = userId,
            User = user,
            DepartmentId = department.Id,
            Department = department,
            PositionId = position?.Id,
            Position = position,
        };

        _context.Employees.Add(employee);
        // Audit rules force IsActive = true / IsDeleted = false on insert,
        // so the intended flags are the defaults here (active, not deleted).
        _context.SaveChanges();

        return employee;
    }

    // =========================================================
    // PositionName projection in GetByUserIdAsync -> ToDto
    // =========================================================

    [Fact]
    public async Task EmployeeWithPosition_PositionNameReturned()
    {
        var department = AddDepartment("D1");
        var position = AddPosition("ENG");
        var employee = AddEmployee("emp-with-position", department, position);

        _context.ChangeTracker.Clear();

        var result = await _queries.GetByUserIdAsync("emp-with-position");

        Assert.NotNull(result);
        var dto = result!.ToDto();
        Assert.Equal("ENG-en", dto.PositionName);
        Assert.Equal(position.Id, dto.PositionId);
    }

    [Fact]
    public async Task EmployeeWithoutPosition_ProfileReturned_PositionNameNull()
    {
        var department = AddDepartment("D2");
        var employee = AddEmployee("emp-no-position", department);

        _context.ChangeTracker.Clear();

        var result = await _queries.GetByUserIdAsync("emp-no-position");

        Assert.NotNull(result);
        var dto = result!.ToDto();
        Assert.Null(dto.PositionName);
        Assert.Null(dto.PositionId);
        Assert.Equal(employee.Id, dto.Id);
    }
}
