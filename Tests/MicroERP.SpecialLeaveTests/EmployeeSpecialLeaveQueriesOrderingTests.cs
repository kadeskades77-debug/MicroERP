using MicroERP.Domin.Entities.EmployeeLeaves;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Special Leave Requests → Details ordering: newest request first.
/// StartDate is the only request date field exposed on SpecialLeaveDto
/// (the same field the special-leave reports query orders by); equal
/// start dates fall back to Id descending so ordering stays deterministic.
/// </summary>
public sealed class EmployeeSpecialLeaveQueriesOrderingTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    private readonly EmployeeSpecialLeaveQueries _queries;

    private readonly int _employeeId;

    public EmployeeSpecialLeaveQueriesOrderingTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"special-leave-ordering-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        // Applies the LeavePolicySeeder HasData model (same pattern as
        // SpecialLeaveTestHarness / LeavePolicySeederTests).
        _context.Database.EnsureCreated();

        _employeeId = SeedEmployee();

        _queries = new EmployeeSpecialLeaveQueries(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    /// <summary>
    /// GetAllAsync includes Employee → User, and ApplicationDbContext puts
    /// an IsDeleted == false query filter on every BaseEntity type, so the
    /// in-memory provider drops leave rows whose principal graph is
    /// missing. Seed User + Department + Employee to satisfy the Includes.
    /// </summary>
    private int SeedEmployee()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "ordering.test@example.com",
            NormalizedUserName = "ORDERING.TEST@EXAMPLE.COM",
            Email = "ordering.test@example.com",
            NormalizedEmail = "ORDERING.TEST@EXAMPLE.COM",
            FullName = "Ordering Test User",
            IsActive = true
        };
        _context.Users.Add(user);

        var department = new Department
        {
            Code = "ORD-1",
            NameAr = "قسم الاختبار",
            NameEn = "Ordering Department"
        };
        _context.Departments.Add(department);

        _context.SaveChanges();

        var employee = new Employee
        {
            Phone = "0000000000",
            Salary = 0m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = user.Id,
            DepartmentId = department.Id
        };
        _context.Employees.Add(employee);

        _context.SaveChanges();

        return employee.Id;
    }

    private int AddLeave(DateOnly startDate)
    {
        var leave = new EmployeeSpecialLeave
        {
            EmployeeId = _employeeId,
            Type = SpecialLeaveType.BereavementFirstDegree,
            StartDate = startDate,
            EndDate = startDate.AddDays(1),
            TotalDays = 2,
            Status = SpecialLeaveStatus.Pending,
            Reason = "ordering fixture"
        };

        _context.EmployeeSpecialLeaves.Add(leave);
        _context.SaveChanges();

        return leave.Id;
    }

    [Fact]
    public async Task GetAllAsync_ReturnsRequestsOrderedByStartDateDescending()
    {
        AddLeave(startDate: new DateOnly(2026, 1, 1));
        AddLeave(startDate: new DateOnly(2026, 6, 1));
        AddLeave(startDate: new DateOnly(2026, 3, 1));

        var result = await _queries.GetAllAsync();

        Assert.Equal(
            new[]
            {
                new DateOnly(2026, 6, 1),
                new DateOnly(2026, 3, 1),
                new DateOnly(2026, 1, 1)
            },
            result.Select(x => x.StartDate));
    }

    [Fact]
    public async Task GetAllAsync_EqualStartDates_AreOrderedByIdDescending()
    {
        var olderId = AddLeave(startDate: new DateOnly(2026, 2, 1));
        var newerId = AddLeave(startDate: new DateOnly(2026, 2, 1));

        var result = await _queries.GetAllAsync();

        Assert.Equal(
            new[] { newerId, olderId },
            result.Select(x => x.Id));
    }
}
