using MicroERP.Application.Features.Recruitment.PublicCareers.Queries;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class PublicJobVacancyQueriesTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PublicJobVacancyQueries _queries;
    private readonly int _departmentId;
    private readonly int _positionId;

    public PublicJobVacancyQueriesTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"publiccareers-vacancy-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        var department = new Department
        {
            Code = "ENG",
            NameAr = "Engineering",
            NameEn = "Engineering"
        };

        var position = new Position
        {
            Code = "DEV",
            NameAr = "Developer",
            NameEn = "Developer"
        };

        _context.Departments.Add(department);
        _context.Positions.Add(position);
        _context.SaveChanges();

        _departmentId = department.Id;
        _positionId = position.Id;

        _queries = new PublicJobVacancyQueries(_context);
    }

    public void Dispose() => _context.Dispose();

    private JobVacancy AddVacancy(
        string code,
        VacancyStatus status,
        DateTime? expiresOn)
    {
        var vacancy = new JobVacancy
        {
            Code = code,
            TitleAr = code,
            TitleEn = code,
            DepartmentId = _departmentId,
            PositionId = _positionId,
            Status = status,
            PublishedOn = status == VacancyStatus.Published
                ? DateTime.UtcNow.AddDays(-1)
                : null,
            ExpiresOn = expiresOn
        };

        _context.JobVacancies.Add(vacancy);
        _context.SaveChanges();

        return vacancy;
    }

    [Fact]
    public async Task GetPublishedPagedAsync_ReturnsOnlyPublishedAndUnexpired()
    {
        AddVacancy("OPEN-NOEXP", VacancyStatus.Published, null);
        AddVacancy("OPEN-FUTURE", VacancyStatus.Published, DateTime.UtcNow.AddDays(10));
        AddVacancy("EXPIRED", VacancyStatus.Published, DateTime.UtcNow.AddDays(-1));
        AddVacancy("DRAFT", VacancyStatus.Draft, null);
        AddVacancy("CLOSED", VacancyStatus.Closed, null);
        AddVacancy("ONHOLD", VacancyStatus.OnHold, null);

        var result = await _queries.GetPublishedPagedAsync(
            search: null,
            pageNumber: 1,
            pageSize: 100);

        Assert.Equal(2, result.TotalCount);
        Assert.Contains(result.Items, x => x.Code == "OPEN-NOEXP");
        Assert.Contains(result.Items, x => x.Code == "OPEN-FUTURE");
        Assert.DoesNotContain(result.Items, x => x.Code == "EXPIRED");
        Assert.DoesNotContain(result.Items, x => x.Code == "DRAFT");
        Assert.DoesNotContain(result.Items, x => x.Code == "CLOSED");
        Assert.DoesNotContain(result.Items, x => x.Code == "ONHOLD");
    }

    [Fact]
    public async Task GetPublishedByIdAsync_ReturnsEligibleVacancy()
    {
        var open = AddVacancy("OPEN-DETAIL", VacancyStatus.Published, null);

        var result = await _queries.GetPublishedByIdAsync(open.Id);

        Assert.NotNull(result);
        Assert.Equal(open.Id, result!.Id);
    }

    [Fact]
    public async Task GetPublishedByIdAsync_ReturnsNull_ForExpiredVacancy()
    {
        var expired = AddVacancy("EXPIRED-DETAIL", VacancyStatus.Published, DateTime.UtcNow.AddDays(-1));

        var result = await _queries.GetPublishedByIdAsync(expired.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublishedByIdAsync_ReturnsNull_ForDraftVacancy()
    {
        var draft = AddVacancy("DRAFT-DETAIL", VacancyStatus.Draft, null);

        var result = await _queries.GetPublishedByIdAsync(draft.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublishedPagedAsync_SearchMatchesCodeAndTitles()
    {
        AddVacancy("UNIQUECODE-123", VacancyStatus.Published, null);
        AddVacancy("OTHER", VacancyStatus.Published, null);

        var result = await _queries.GetPublishedPagedAsync(
            "uniquecode",
            pageNumber: 1,
            pageSize: 100);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("UNIQUECODE-123", result.Items[0].Code);
    }
}
