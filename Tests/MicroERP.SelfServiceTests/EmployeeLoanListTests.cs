using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using Xunit;

namespace MicroERP.SelfServiceTests;

// The list/search facts create their loans through CreateAsync, which
// uses BeginTransactionAsync, so they need the same ephemeral LocalDB
// database as EmployeeLoanCreateTests (the InMemory EF provider cannot
// run transactions). The database is created and dropped by the fixture;
// no development or hosting database is touched.
// Joined to the same collection so xunit never runs two classes against
// the same database name in parallel.
[Collection("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanListTests
    : IClassFixture<EmployeeLoanCreateTestEnvironment>,
      IDisposable
{
    private readonly EmployeeLoanCreateHarness _harness;

    public EmployeeLoanListTests(
        EmployeeLoanCreateTestEnvironment environment)
    {
        _harness = environment.CreateHarness();
    }

    public void Dispose()
    {
        _harness.Dispose();
    }


    // =========================================================
    // Search (PagedRequest.Search: title + employee name)
    // =========================================================

    [Fact]
    public async Task GetAll_Search_MatchesLoanTitle()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var employee = _harness.AddEmployee(
            fullName: "Search Title Employee " + suffix);

        var created = await _harness.Service.CreateAsync(
            EmployeeLoanCreateHarness.MakeDto(
                employee.Id,
                title: "ZZUniqueLoanTitle " + suffix));

        Assert.True(created.Success, created.Message);

        var result = await SearchAsync(
            "zzuniqueloantitle " + suffix);

        Assert.True(result.Success, result.Message);

        var item = Assert.Single(result.Data!.Items);
        Assert.Equal(created.Data!.Id, item.Id);
        Assert.Equal("ZZUniqueLoanTitle " + suffix, item.Title);
    }

    [Fact]
    public async Task GetAll_Search_MatchesEmployeeName()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var target = _harness.AddEmployee(
            fullName: "Named Borrower " + suffix);

        var other = _harness.AddEmployee(
            fullName: "Other Person " + suffix);

        Assert.True(
            (await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    target.Id,
                    title: "Standard Loan"))).Success);

        Assert.True(
            (await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    other.Id,
                    title: "Standard Loan"))).Success);

        var result = await SearchAsync(
            "named borrower " + suffix);

        Assert.True(result.Success, result.Message);

        var item = Assert.Single(result.Data!.Items);
        Assert.Equal(target.Id, item.EmployeeId);
    }

    [Fact]
    public async Task GetAll_Search_NoMatch_ReturnsEmptyPage()
    {
        var result = await SearchAsync(
            "no-such-loan-" + Guid.NewGuid().ToString("N"));

        Assert.True(result.Success, result.Message);
        Assert.Empty(result.Data!.Items);
        Assert.Equal(0, result.Data.TotalCount);
    }

    [Fact]
    public async Task GetAll_Search_CombinesWithExistingFilters()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var first = _harness.AddEmployee(
            fullName: "Combo Employee One " + suffix);

        var second = _harness.AddEmployee(
            fullName: "Combo Employee Two " + suffix);

        Assert.True(
            (await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    first.Id,
                    title: "Combo Keyword " + suffix))).Success);

        Assert.True(
            (await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    second.Id,
                    title: "Combo Keyword " + suffix))).Success);

        var result = await SearchAsync(
            "combo keyword " + suffix,
            new EmployeeLoanFilterDto
            {
                EmployeeId = first.Id,
            });

        Assert.True(result.Success, result.Message);

        var item = Assert.Single(result.Data!.Items);
        Assert.Equal(first.Id, item.EmployeeId);
        Assert.Equal("Combo Keyword " + suffix, item.Title);
    }


    // =========================================================
    // Pagination (PagedRequest is the single pagination source)
    // =========================================================

    [Fact]
    public async Task GetAll_Pagination_ComesFromPagedRequest()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        for (var i = 0; i < 3; i++)
        {
            var employee = _harness.AddEmployee(
                fullName: "Paged Employee " + i + " " + suffix);

            var created = await _harness.Service.CreateAsync(
                EmployeeLoanCreateHarness.MakeDto(
                    employee.Id,
                    title: "Pager Loan " + suffix));

            Assert.True(created.Success, created.Message);
        }

        var filter = new EmployeeLoanFilterDto
        {
            Title = "Pager Loan " + suffix,
        };

        var firstPage = await _harness.Service.GetAllAsync(
            filter,
            new PagedRequest
            {
                PageNumber = 1,
                PageSize = 2,
            });

        var secondPage = await _harness.Service.GetAllAsync(
            filter,
            new PagedRequest
            {
                PageNumber = 2,
                PageSize = 2,
            });

        Assert.True(firstPage.Success, firstPage.Message);
        Assert.True(secondPage.Success, secondPage.Message);

        Assert.Equal(3, firstPage.Data!.TotalCount);
        Assert.Equal(2, firstPage.Data.Items.Count);
        Assert.Equal(1, firstPage.Data.PageNumber);
        Assert.Equal(2, firstPage.Data.PageSize);

        Assert.Equal(3, secondPage.Data!.TotalCount);
        Assert.Single(secondPage.Data.Items);
        Assert.Equal(2, secondPage.Data.PageNumber);
        Assert.Equal(2, secondPage.Data.PageSize);

        var ids =
            firstPage.Data.Items.Select(x => x.Id)
                .Concat(secondPage.Data.Items.Select(x => x.Id))
                .ToList();

        Assert.Equal(3, ids.Distinct().Count());
    }


    // =========================================================
    // Contract pins
    // =========================================================

    [Fact]
    public void FilterDto_DoesNotExposePaginationProperties()
    {
        var propertyNames = typeof(EmployeeLoanFilterDto)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain("PageNumber", propertyNames);
        Assert.DoesNotContain("PageSize", propertyNames);
        Assert.Contains("EmployeeId", propertyNames);
        Assert.Contains("Title", propertyNames);
    }

    [Fact]
    public void PagedRequest_ExposesSearchAndPagination()
    {
        var propertyNames = typeof(PagedRequest)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Search", propertyNames);
        Assert.Contains("PageNumber", propertyNames);
        Assert.Contains("PageSize", propertyNames);
    }


    // =========================================================
    // Helpers
    // =========================================================

    private Task<Result<PagedResult<EmployeeLoanDto>>> SearchAsync(
        string search,
        EmployeeLoanFilterDto? filter = null) =>
        _harness.Service.GetAllAsync(
            filter ?? new EmployeeLoanFilterDto(),
            new PagedRequest
            {
                Search = search,
            });
}
