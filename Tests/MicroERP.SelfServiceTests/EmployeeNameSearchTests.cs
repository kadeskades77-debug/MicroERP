using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// Employee List name search: the Name branch of EmployeeQueries.GetAllAsync
/// must match any part of User.FullName (substring), not only a prefix.
/// Searching "ham" or "kada" against "Mohammed Hashem Alkadas" must hit.
/// </summary>
public sealed class EmployeeNameSearchTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly EmployeeQueries _queries;

    public EmployeeNameSearchTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"employee-name-search-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
        _queries = new EmployeeQueries(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // =========================================================
    // Helpers
    // =========================================================

    private Employee AddEmployee(string userId, string fullName)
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
            UserName = userId,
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
        };

        _context.Employees.Add(employee);
        // Audit rules force IsActive = true / IsDeleted = false on insert,
        // so the intended flags are the defaults here (active, not deleted).
        _context.SaveChanges();

        return employee;
    }

    private Task<List<EmployeeListDto>> SearchAsync(string term) =>
        _queries.GetAllAsync(new EmployeeFilterDto
        {
            Search = term,
            SearchBy = EmployeeSearchBy.Name,
        });

    // =========================================================
    // Substring matching on the full name
    // =========================================================

    [Fact]
    public async Task NameSearch_Prefix_Matches()
    {
        var target = AddEmployee(
            "emp-prefix", "Mohammed Hashem Alkadas");
        AddEmployee("emp-prefix-other", "Someone Else");

        var result = await SearchAsync("Mohammed");

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
        Assert.Equal("Mohammed Hashem Alkadas", dto.FullName);
    }

    [Fact]
    public async Task NameSearch_MiddleOfName_Matches()
    {
        var target = AddEmployee(
            "emp-middle", "Mohammed Hashem Alkadas");

        var result = await SearchAsync("Hashem");

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
    }

    [Fact]
    public async Task NameSearch_EndOfName_Matches()
    {
        var target = AddEmployee(
            "emp-end", "Mohammed Hashem Alkadas");

        var result = await SearchAsync("Alkadas");

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
    }

    [Theory]
    [InlineData("ham")]
    [InlineData("kada")]
    public async Task NameSearch_PartialFragment_Matches(string term)
    {
        var target = AddEmployee(
            "emp-fragment-" + term, "Mohammed Hashem Alkadas");

        var result = await SearchAsync(term);

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
    }

    [Theory]
    [InlineData("MOHAMMED")]
    [InlineData("HAM")]
    [InlineData("alkadas")]
    public async Task NameSearch_IsCaseInsensitive(string term)
    {
        var target = AddEmployee(
            "emp-case-" + term, "Mohammed Hashem Alkadas");
        AddEmployee("emp-case-other", "Someone Else");

        var result = await SearchAsync(term);

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
    }

    [Theory]
    [InlineData("حسام")]
    [InlineData("سام")]
    [InlineData("القادة")]
    public async Task NameSearch_ArabicSubstring_Matches(string term)
    {
        var target = AddEmployee(
            "emp-ar-target", "محمد حسام القادة");
        AddEmployee("emp-ar-other", "أحمد آخر");

        var result = await SearchAsync(term);

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);
    }

    [Fact]
    public async Task NameSearch_NoMatch_ReturnsEmpty()
    {
        AddEmployee("emp-nomatch", "Mohammed Hashem Alkadas");

        var result = await SearchAsync("Zzzz");

        Assert.Empty(result);
    }

    // =========================================================
    // Search runs over the whole set before any client-side slicing
    // =========================================================

    [Fact]
    public async Task NameSearch_MatchBeyondFirstPage_IsReturned()
    {
        for (var i = 1; i <= 20; i++)
        {
            AddEmployee(
                $"emp-filler-{i}",
                $"Filler Person {i:D2}");
        }

        var target = AddEmployee(
            "emp-last", "Zebulon Alkadas");

        var result = await SearchAsync("Alkadas");

        var dto = Assert.Single(result);
        Assert.Equal(target.Id, dto.Id);

        Assert.DoesNotContain(
            result,
            x => x.FullName.StartsWith("Filler Person"));
    }
}
