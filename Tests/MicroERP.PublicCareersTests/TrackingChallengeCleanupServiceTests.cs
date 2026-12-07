using System.Security.Cryptography;
using MicroERP.Application.Features.Recruitment.BackgroundJobs.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class TrackingChallengeCleanupServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    private readonly ApplicationTrackingChallengeCleanupService _service;

    private readonly int _applicationId;

    public TrackingChallengeCleanupServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"tracking-cleanup-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        var department = new Department
        {
            Code = "CLN",
            NameAr = "Engineering",
            NameEn = "Engineering"
        };

        var position = new Position
        {
            Code = "CLND",
            NameAr = "Developer",
            NameEn = "Developer"
        };

        _context.Departments.Add(department);
        _context.Positions.Add(position);
        _context.SaveChanges();

        var vacancy = new JobVacancy
        {
            Code = "CLN01",
            TitleAr = "Vacancy",
            TitleEn = "Cleanup Vacancy",
            DepartmentId = department.Id,
            PositionId = position.Id,
            Status = VacancyStatus.Published,
            ExpiresOn = DateTime.UtcNow.AddDays(30)
        };

        _context.JobVacancies.Add(vacancy);
        _context.SaveChanges();

        var candidate = new Candidate
        {
            FullName = "Cleanup Applicant",
            Email = "cleanup@example.com",
            Source = CandidateSource.Direct
        };

        _context.Candidates.Add(candidate);
        _context.SaveChanges();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            Reference = "APP-2026-000099",
            Status = ApplicationStatus.Submitted,
            AppliedOn = DateTime.UtcNow.AddDays(-5)
        };

        _context.JobApplications.Add(application);
        _context.SaveChanges();

        _applicationId = application.Id;

        _service = new ApplicationTrackingChallengeCleanupService(
            _context,
            NullLogger<ApplicationTrackingChallengeCleanupService>.Instance);
    }

    public void Dispose() => _context.Dispose();

    private ApplicationTrackingChallenge AddChallenge(
        DateTime expiresAtUtc,
        bool consumed = false,
        bool deliveryFailed = false,
        bool softDeleted = false)
    {
        var challenge = new ApplicationTrackingChallenge
        {
            JobApplicationId = _applicationId,
            SecretHash = new byte[32],
            Salt = RandomNumberGenerator.GetBytes(16),
            CreatedAtUtc = expiresAtUtc.AddMinutes(-15),
            ExpiresAtUtc = expiresAtUtc,
            ConsumedAtUtc = consumed
                ? expiresAtUtc.AddMinutes(-14)
                : null,
            DeliveryFailedAtUtc = deliveryFailed
                ? expiresAtUtc.AddMinutes(-14)
                : null
        };

        _context.Set<ApplicationTrackingChallenge>().Add(challenge);
        _context.SaveChanges();

        if (softDeleted)
        {
            // Audit rules force IsDeleted = false on inserts, so the
            // soft-delete flag must be applied afterwards.
            challenge.IsDeleted = true;
            _context.SaveChanges();
        }

        return challenge;
    }

    private int RemainingCount() =>
        _context.Set<ApplicationTrackingChallenge>()
            .IgnoreQueryFilters()
            .Count(x => x.JobApplicationId == _applicationId);

    [Fact]
    public async Task Cleanup_RemovesChallengesExpiredBeyondRetention()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-31));
        AddChallenge(DateTime.UtcNow.AddDays(-45));

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(2, deleted);
        Assert.Equal(0, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_KeepsChallengesExpiredWithinRetention()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-29));

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(0, deleted);
        Assert.Equal(1, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_KeepsUnexpiredChallenges()
    {
        AddChallenge(DateTime.UtcNow.AddHours(1));
        AddChallenge(DateTime.UtcNow.AddDays(7));

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(0, deleted);
        Assert.Equal(2, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_RemovesExpiredConsumedAndDeliveryFailedChallenges()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-31), consumed: true);
        AddChallenge(DateTime.UtcNow.AddDays(-32), deliveryFailed: true);

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(2, deleted);
        Assert.Equal(0, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_RemovesSoftDeletedExpiredChallenges()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-31), softDeleted: true);

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(1, deleted);
        Assert.Equal(0, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_KeepsSoftDeletedButUnexpiredChallenges()
    {
        AddChallenge(DateTime.UtcNow.AddDays(1), softDeleted: true);

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(0, deleted);
        Assert.Equal(1, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_IsIdempotent()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-31));

        var first = await _service.CleanupExpiredChallengesAsync();
        var second = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(0, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_RemovesAllExpiredChallengesAcrossBoundedBatches()
    {
        for (var i = 0; i < 510; i++)
        {
            AddChallenge(DateTime.UtcNow.AddDays(-31));
        }

        var deleted = await _service.CleanupExpiredChallengesAsync();

        Assert.Equal(510, deleted);
        Assert.Equal(0, RemainingCount());
    }

    [Fact]
    public async Task Cleanup_AlreadyCanceledToken_ReturnsWithoutDeleting()
    {
        AddChallenge(DateTime.UtcNow.AddDays(-31));

        var deleted = await _service.CleanupExpiredChallengesAsync(
            new CancellationToken(canceled: true));

        Assert.Equal(0, deleted);
        Assert.Equal(1, RemainingCount());
    }
}
