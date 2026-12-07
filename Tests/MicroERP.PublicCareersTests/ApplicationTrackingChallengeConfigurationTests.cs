using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class ApplicationTrackingChallengeConfigurationTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public ApplicationTrackingChallengeConfigurationTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"publiccareers-tracking-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public void Model_IncludesApplicationTrackingChallenge()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge));

        Assert.NotNull(entityType);
        Assert.Equal("ApplicationTrackingChallenges", entityType!.GetTableName());
    }

    [Fact]
    public void DbSet_IsRegistered()
    {
        Assert.NotNull(_context.ApplicationTrackingChallenges);
    }

    [Fact]
    public void RequiredAndNullableFields_AreConfigured()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.JobApplicationId))!.IsNullable);
        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.SecretHash))!.IsNullable);
        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.Salt))!.IsNullable);
        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.CreatedAtUtc))!.IsNullable);
        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.ExpiresAtUtc))!.IsNullable);
        Assert.False(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.AttemptCount))!.IsNullable);

        Assert.True(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.ConsumedAtUtc))!.IsNullable);
        Assert.True(entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.DeliveryFailedAtUtc))!.IsNullable);
    }

    [Fact]
    public void SecretHashAndSalt_AreRequiredBinaryProperties()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        // The InMemory provider strips relational store-type annotations,
        // so the exact varbinary(32)/varbinary(16) lengths are pinned by the
        // migration file (20261014020605_AddApplicationTrackingChallenges)
        // rather than asserted here. Here we verify the CLR type and
        // requiredness that InMemory does retain.
        var secretHash = entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.SecretHash))!;
        var salt = entityType
            .FindProperty(nameof(ApplicationTrackingChallenge.Salt))!;

        Assert.Equal(typeof(byte[]), secretHash.ClrType);
        Assert.Equal(typeof(byte[]), salt.ClrType);
        Assert.False(secretHash.IsNullable);
        Assert.False(salt.IsNullable);
    }

    [Fact]
    public void LookupIndex_CoversApplicationConsumedAndExpiryState()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        var index = entityType.GetIndexes().Single(x =>
            x.Properties.Select(p => p.Name).SequenceEqual(new[]
            {
                nameof(ApplicationTrackingChallenge.JobApplicationId),
                nameof(ApplicationTrackingChallenge.ConsumedAtUtc),
                nameof(ApplicationTrackingChallenge.ExpiresAtUtc)
            }));

        Assert.False(index.IsUnique);
    }

    [Fact]
    public void ForeignKeys_ToJobApplication_RequiredCascade()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        var foreignKey = Assert.Single(entityType.GetForeignKeys());

        Assert.Equal(typeof(JobApplication), foreignKey.PrincipalEntityType.ClrType);
        Assert.True(foreignKey.IsRequired);
        Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void SoftDeleteQueryFilter_IsApplied()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        Assert.NotNull(entityType.GetQueryFilter());
    }

    [Fact]
    public void NoEmailOrRedundantPiiProperty_Exists()
    {
        var entityType = _context.Model
            .FindEntityType(typeof(ApplicationTrackingChallenge))!;

        Assert.Null(entityType.FindProperty("Email"));
        Assert.Null(entityType.FindProperty("TrackingToken"));
        Assert.Null(entityType.FindProperty("VerificationCode"));
    }

    [Fact]
    public async Task Challenge_RoundTrip_PreservesProtectedMaterialAndDefaults()
    {
        var department = new Department
        {
            Code = "HR",
            NameAr = "HR",
            NameEn = "HR"
        };

        var position = new Position
        {
            Code = "REC",
            NameAr = "Recruiter",
            NameEn = "Recruiter"
        };

        _context.Departments.Add(department);
        _context.Positions.Add(position);
        await _context.SaveChangesAsync();

        var vacancy = new JobVacancy
        {
            Code = "TRACK",
            TitleAr = "TRACK",
            TitleEn = "TRACK",
            DepartmentId = department.Id,
            PositionId = position.Id,
            Status = VacancyStatus.Published
        };

        var candidate = new Candidate
        {
            FullName = "Track Applicant",
            Email = "track@example.com"
        };

        _context.JobVacancies.Add(vacancy);
        _context.Candidates.Add(candidate);
        await _context.SaveChangesAsync();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            AppliedOn = DateTime.UtcNow,
            Status = ApplicationStatus.Submitted,
            Reference = "APP-2026-000042"
        };

        _context.JobApplications.Add(application);
        await _context.SaveChangesAsync();

        var now = DateTime.UtcNow;

        var challenge = new ApplicationTrackingChallenge
        {
            JobApplicationId = application.Id,
            SecretHash = new byte[32],
            Salt = new byte[16],
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(15),
            AttemptCount = 0
        };

        for (var i = 0; i < challenge.SecretHash.Length; i++)
            challenge.SecretHash[i] = (byte)i;

        for (var i = 0; i < challenge.Salt.Length; i++)
            challenge.Salt[i] = (byte)(i + 1);

        _context.ApplicationTrackingChallenges.Add(challenge);
        await _context.SaveChangesAsync();

        _context.ChangeTracker.Clear();

        var loaded = await _context.ApplicationTrackingChallenges
            .SingleAsync(x => x.Id == challenge.Id);

        Assert.Equal(application.Id, loaded.JobApplicationId);
        Assert.Equal(challenge.SecretHash, loaded.SecretHash);
        Assert.Equal(challenge.Salt, loaded.Salt);
        Assert.Equal(0, loaded.AttemptCount);
        Assert.Equal(challenge.CreatedAtUtc, loaded.CreatedAtUtc);
        Assert.Equal(challenge.ExpiresAtUtc, loaded.ExpiresAtUtc);
        Assert.Null(loaded.ConsumedAtUtc);
        Assert.Null(loaded.DeliveryFailedAtUtc);
        Assert.False(loaded.IsDeleted);
        Assert.True(loaded.IsActive);
    }
}
