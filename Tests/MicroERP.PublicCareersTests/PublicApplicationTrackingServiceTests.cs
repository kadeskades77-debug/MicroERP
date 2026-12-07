using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MicroERP.Application.Common.Email.DTOs;
using MicroERP.Application.Common.Email.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Security;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Persistence;
using MicroERP.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class PublicApplicationTrackingServiceTests : IDisposable
{
    private const string ApplicantEmail = "applicant@example.com";

    private const string ApplicationReference = "APP-2026-000042";

    private const string VacancyTitle = "Public Careers Vacancy";

    // Base64 of the bytes 0..31 (32-byte development-only test key).
    private const string TestHmacKey =
        "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    private static readonly byte[] TestKeyBytes =
        Convert.FromBase64String(TestHmacKey);

    private readonly ApplicationDbContext _context;

    private readonly FakeEmailService _email = new();

    private readonly PublicApplicationTrackingService _service;

    private readonly int _applicationId;

    public PublicApplicationTrackingServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"tracking-svc-{Guid.NewGuid()}")
            .ConfigureWarnings(
                x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new ApplicationDbContext(options);

        var department = new Department
        {
            Code = "TRK",
            NameAr = "Engineering",
            NameEn = "Engineering"
        };

        var position = new Position
        {
            Code = "TRKD",
            NameAr = "Developer",
            NameEn = "Developer"
        };

        _context.Departments.Add(department);
        _context.Positions.Add(position);
        _context.SaveChanges();

        var vacancy = new JobVacancy
        {
            Code = "TRK01",
            TitleAr = "Vacancy",
            TitleEn = VacancyTitle,
            DepartmentId = department.Id,
            PositionId = position.Id,
            Status = VacancyStatus.Published,
            ExpiresOn = DateTime.UtcNow.AddDays(30)
        };

        _context.JobVacancies.Add(vacancy);
        _context.SaveChanges();

        var candidate = new Candidate
        {
            FullName = "Test Applicant",
            Email = ApplicantEmail,
            Source = CandidateSource.Direct
        };

        _context.Candidates.Add(candidate);
        _context.SaveChanges();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            Reference = ApplicationReference,
            Status = ApplicationStatus.Submitted,
            AppliedOn = new DateTime(2026, 9, 1, 10, 30, 0, DateTimeKind.Utc)
        };

        _context.JobApplications.Add(application);
        _context.SaveChanges();

        _applicationId = application.Id;

        _service = CreateService(_context, _email);
    }

    public void Dispose() => _context.Dispose();

    // =========================================================
    // Helpers
    // =========================================================

    private static PublicApplicationTrackingService CreateService(
        ApplicationDbContext context,
        IEmailService email,
        string? hmacKey = TestHmacKey)
    {
        return new PublicApplicationTrackingService(
            context,
            email,
            new UnitOfWork(context),
            Options.Create(new TrackingSecurityOptions { HmacKey = hmacKey }),
            NullLogger<PublicApplicationTrackingService>.Instance);
    }

    private static PublicTrackingChallengeRequestDto Request(
        string reference = ApplicationReference,
        string email = ApplicantEmail)
    {
        return new PublicTrackingChallengeRequestDto
        {
            ApplicationReference = reference,
            Email = email
        };
    }

    private static PublicTrackingChallengeVerifyDto Verify(
        string code,
        string reference = ApplicationReference,
        string email = ApplicantEmail)
    {
        return new PublicTrackingChallengeVerifyDto
        {
            ApplicationReference = reference,
            Email = email,
            Code = code
        };
    }

    private IQueryable<ApplicationTrackingChallenge> Challenges =>
        _context.Set<ApplicationTrackingChallenge>();

    private static void AssertGenericAccepted(
        Result<PublicTrackingChallengeRequestResultDto> result)
    {
        Assert.True(result.Success);
        Assert.True(result.RequiresConfirmation);
        Assert.Null(result.Data);
        Assert.Equal(
            PublicApplicationTrackingService.RequestGenericMessage,
            result.Message);
    }

    private static string ExtractCode(EmailMessage message)
    {
        var match = Regex.Match(message.Body, @"\b(\d{6})\b");
        Assert.True(match.Success, "Expected a six-digit code in the email body.");
        return match.Groups[1].Value;
    }

    private static string WrongCodeFor(string real)
    {
        foreach (var candidate in new[] { "111111", "222222", "333333", "999999", "000000" })
        {
            if (candidate != real)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No wrong code candidate.");
    }

    private static byte[] ComputeExpectedHash(byte[] salt, string code)
    {
        var codeBytes = Encoding.UTF8.GetBytes(code);
        var material = new byte[salt.Length + codeBytes.Length];
        Buffer.BlockCopy(salt, 0, material, 0, salt.Length);
        Buffer.BlockCopy(codeBytes, 0, material, salt.Length, codeBytes.Length);
        return HMACSHA256.HashData(TestKeyBytes, material);
    }

    private ApplicationTrackingChallenge SeedChallenge(
        string code,
        DateTime createdAtUtc,
        TimeSpan? lifetime = null,
        int attemptCount = 0,
        DateTime? consumedAtUtc = null,
        DateTime? deliveryFailedAtUtc = null)
    {
        var salt = RandomNumberGenerator.GetBytes(
            PublicApplicationTrackingService.SaltLength);

        var challenge = new ApplicationTrackingChallenge
        {
            JobApplicationId = _applicationId,
            SecretHash = ComputeExpectedHash(salt, code),
            Salt = salt,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = createdAtUtc +
                (lifetime ?? PublicApplicationTrackingService.ChallengeLifetime),
            AttemptCount = attemptCount,
            ConsumedAtUtc = consumedAtUtc,
            DeliveryFailedAtUtc = deliveryFailedAtUtc
        };

        _context.Set<ApplicationTrackingChallenge>().Add(challenge);
        _context.SaveChanges();

        return challenge;
    }

    // =========================================================
    // Policy constants
    // =========================================================

    [Fact]
    public void ApprovedPolicies_AreUnchanged()
    {
        Assert.Equal(TimeSpan.FromMinutes(15),
            PublicApplicationTrackingService.ChallengeLifetime);
        Assert.Equal(TimeSpan.FromSeconds(60),
            PublicApplicationTrackingService.ResendCooldown);
        Assert.Equal(5,
            PublicApplicationTrackingService.MaxVerificationAttempts);
        Assert.Equal(6, PublicApplicationTrackingService.CodeDigits);
    }

    [Fact]
    public void GeneratedCodes_AreAlwaysSixDigits()
    {
        for (var i = 0; i < 200; i++)
        {
            var code = PublicApplicationTrackingService.GenerateCode();
            Assert.Matches(@"^\d{6}$", code);
        }

        Assert.Equal("000000", PublicApplicationTrackingService.FormatCode(0));
        Assert.Equal("000042", PublicApplicationTrackingService.FormatCode(42));
        Assert.Equal("999999", PublicApplicationTrackingService.FormatCode(999999));
    }

    // =========================================================
    // D2 — Challenge request
    // =========================================================

    [Fact]
    public async Task RequestChallenge_MatchingReference_CreatesChallengeAndDeliversCode()
    {
        var result = await _service.RequestChallengeAsync(Request());

        AssertGenericAccepted(result);

        var challenge = Assert.Single(Challenges);
        Assert.Equal(_applicationId, challenge.JobApplicationId);
        Assert.Equal(PublicApplicationTrackingService.SecretHashLength,
            challenge.SecretHash.Length);
        Assert.Equal(PublicApplicationTrackingService.SaltLength,
            challenge.Salt.Length);
        Assert.Equal(0, challenge.AttemptCount);
        Assert.Null(challenge.ConsumedAtUtc);
        Assert.Null(challenge.DeliveryFailedAtUtc);
        Assert.Equal(
            PublicApplicationTrackingService.ChallengeLifetime,
            challenge.ExpiresAtUtc - challenge.CreatedAtUtc);

        var message = Assert.Single(_email.SentMessages);
        Assert.Equal(ApplicantEmail, message.To);
        Assert.False(message.IsHtml);

        var code = ExtractCode(message);

        // Only the HMAC digest is persisted; the plaintext code is not.
        Assert.Equal(
            ComputeExpectedHash(challenge.Salt, code),
            challenge.SecretHash);
    }

    [Fact]
    public async Task RequestChallenge_PersistsChallengeBeforeEmailDelivery()
    {
        var challengesAtDelivery = -1;

        _email.OnSend = _ =>
        {
            challengesAtDelivery = Challenges
                .Count(x => x.JobApplicationId == _applicationId);
        };

        var result = await _service.RequestChallengeAsync(Request());

        AssertGenericAccepted(result);
        Assert.Equal(1, challengesAtDelivery);
    }

    [Fact]
    public async Task RequestChallenge_UnknownReference_ReturnsGenericResponse_NoSideEffects()
    {
        var result = await _service.RequestChallengeAsync(
            Request("APP-NOPE-000001"));

        AssertGenericAccepted(result);
        Assert.Empty(Challenges);
        Assert.Empty(_email.SentMessages);
    }

    [Fact]
    public async Task RequestChallenge_WrongEmail_ReturnsGenericResponse_NoSideEffects()
    {
        var result = await _service.RequestChallengeAsync(
            Request(ApplicationReference, "other@example.com"));

        AssertGenericAccepted(result);
        Assert.Empty(Challenges);
        Assert.Empty(_email.SentMessages);
    }

    [Fact]
    public async Task RequestChallenge_AllOutcomes_AreIndistinguishable()
    {
        var unknownReference = await _service.RequestChallengeAsync(
            Request("APP-NOPE-000001"));

        var wrongEmail = await _service.RequestChallengeAsync(
            Request(ApplicationReference, "other@example.com"));

        var valid = await _service.RequestChallengeAsync(Request());

        var cooldownBlocked = await _service.RequestChallengeAsync(Request());

        var outcomes = new[]
        {
            unknownReference, wrongEmail, valid, cooldownBlocked
        };

        foreach (var outcome in outcomes)
        {
            AssertGenericAccepted(outcome);
        }

        // Only the valid request produced a delivery, yet every response
        // byte is identical: the endpoint never discloses existence.
        Assert.Single(_email.SentMessages);
        Assert.Equal(1, Challenges.Count());
    }

    [Fact]
    public async Task RequestChallenge_MalformedInput_ReturnsValidationFailure_NoSideEffects()
    {
        var badEmail = await _service.RequestChallengeAsync(
            Request(ApplicationReference, "not-an-email"));

        Assert.False(badEmail.Success);
        Assert.False(badEmail.RequiresConfirmation);
        Assert.Equal(
            PublicApplicationTrackingService.RequestValidationMessage,
            badEmail.Message);

        var nullDto = await _service.RequestChallengeAsync(null!);

        Assert.False(nullDto.Success);
        Assert.Equal(
            PublicApplicationTrackingService.RequestValidationMessage,
            nullDto.Message);

        Assert.Empty(Challenges);
        Assert.Empty(_email.SentMessages);
    }

    [Fact]
    public async Task RequestChallenge_WithinCooldown_DoesNotCreateSecondChallengeOrEmail()
    {
        var first = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(first);

        var second = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(second);

        Assert.Single(Challenges);
        Assert.Single(_email.SentMessages);
    }

    [Fact]
    public async Task RequestChallenge_CooldownElapsed_CreatesNewChallenge_AndOldCodeNoLongerVerifies()
    {
        var first = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(first);

        var challenge1 = Assert.Single(Challenges);
        challenge1.CreatedAtUtc = challenge1.CreatedAtUtc
            - PublicApplicationTrackingService.ResendCooldown
            - TimeSpan.FromSeconds(1);
        await _context.SaveChangesAsync();

        var second = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(second);

        Assert.Equal(2, Challenges.Count());
        Assert.Equal(2, _email.SentMessages.Count);

        var code1 = ExtractCode(_email.SentMessages[0]);
        var code2 = ExtractCode(_email.SentMessages[1]);

        var oldCode = await _service.VerifyAsync(Verify(code1));
        Assert.False(oldCode.Success);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationGenericFailureMessage,
            oldCode.Message);

        var newCode = await _service.VerifyAsync(Verify(code2));
        Assert.True(newCode.Success);
    }

    [Fact]
    public async Task RequestChallenge_EmailDeliveryFailure_MarksChallengeUnusable_AndReturnsGenericResponse()
    {
        _email.ExceptionToThrow = new InvalidOperationException("smtp down");

        var result = await _service.RequestChallengeAsync(Request());

        AssertGenericAccepted(result);

        var challenge = Assert.Single(Challenges);
        Assert.NotNull(challenge.DeliveryFailedAtUtc);
        Assert.Null(challenge.ConsumedAtUtc);
        Assert.Empty(_email.SentMessages);
    }

    [Fact]
    public async Task RequestChallenge_MissingHmacKey_FailsClosedBeforeAnyDatabaseAccess()
    {
        var missingKey = CreateService(_context, _email, hmacKey: "");
        var nullKey = CreateService(_context, _email, hmacKey: null);

        var missingEx = await Assert.ThrowsAsync<InvalidOperationException>(
            () => missingKey.RequestChallengeAsync(Request()));

        var nullEx = await Assert.ThrowsAsync<InvalidOperationException>(
            () => nullKey.RequestChallengeAsync(Request()));

        Assert.Equal(
            "Tracking security configuration is invalid.",
            missingEx.Message);
        Assert.Equal(
            "Tracking security configuration is invalid.",
            nullEx.Message);

        Assert.Empty(Challenges);
        Assert.Empty(_email.SentMessages);
    }

    // =========================================================
    // D3 — Verification
    // =========================================================

    [Fact]
    public async Task Verify_CorrectCode_ReturnsSafeSnapshotWithOnlyPublicFields()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        var code = ExtractCode(Assert.Single(_email.SentMessages));

        var result = await _service.VerifyAsync(Verify(code));

        Assert.True(result.Success);
        Assert.False(result.RequiresConfirmation);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationSuccessMessage,
            result.Message);

        var snapshot = Assert.IsType<PublicApplicationStatusDto>(result.Data);
        Assert.Equal(ApplicationReference, snapshot.ApplicationReference);
        Assert.Equal(VacancyTitle, snapshot.VacancyTitleEn);
        Assert.Equal(ApplicationStatus.Submitted, snapshot.Status);
        Assert.Equal(
            new DateTime(2026, 9, 1, 10, 30, 0, DateTimeKind.Utc),
            snapshot.AppliedOn);

        var propertyNames = snapshot.GetType()
            .GetProperties()
            .Select(p => p.Name)
            .ToList();

        Assert.Equal(
            new[] { "ApplicationReference", "AppliedOn", "Status", "VacancyTitleEn" },
            propertyNames.OrderBy(x => x, StringComparer.Ordinal).ToArray());

        var challenge = Assert.Single(Challenges);
        Assert.NotNull(challenge.ConsumedAtUtc);
    }

    [Fact]
    public async Task Verify_CorrectCodeWithUppercaseEmail_Succeeds()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        var code = ExtractCode(Assert.Single(_email.SentMessages));

        var result = await _service.VerifyAsync(
            Verify(code, email: "APPLICANT@EXAMPLE.COM"));

        Assert.True(result.Success);
    }

    [Fact]
    public async Task Verify_UnknownReference_ReturnsSameFailureAsWrongCode()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        var code = ExtractCode(Assert.Single(_email.SentMessages));
        var wrong = WrongCodeFor(code);

        var wrongCode = await _service.VerifyAsync(Verify(wrong));
        var unknownReference = await _service.VerifyAsync(
            Verify(wrong, reference: "APP-NOPE-000001"));

        Assert.False(wrongCode.Success);
        Assert.False(unknownReference.Success);
        Assert.Equal(wrongCode.Message, unknownReference.Message);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationGenericFailureMessage,
            unknownReference.Message);

        // Only the wrong-code attempt was recorded; the unknown reference
        // never touched the challenge.
        var challenge = Assert.Single(Challenges);
        Assert.Equal(1, challenge.AttemptCount);
    }

    [Fact]
    public async Task Verify_WrongEmail_ReturnsSameFailure_NoAttemptRecorded()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        var code = ExtractCode(Assert.Single(_email.SentMessages));

        var wrongEmail = await _service.VerifyAsync(
            Verify(code, email: "other@example.com"));
        var wrongCode = await _service.VerifyAsync(
            Verify(WrongCodeFor(code)));

        Assert.False(wrongEmail.Success);
        Assert.False(wrongCode.Success);
        Assert.Equal(wrongCode.Message, wrongEmail.Message);

        // Email mismatch is rejected before the challenge is read.
        var challenge = Assert.Single(Challenges);
        Assert.Equal(1, challenge.AttemptCount);
    }

    [Fact]
    public async Task Verify_MalformedCode_ReturnsGenericFailure_NoAttemptRecorded()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        foreach (var malformed in new[] { "12345", "1234567", "abcdef", "" })
        {
            var result = await _service.VerifyAsync(Verify(malformed));

            Assert.False(result.Success);
            Assert.Equal(
                PublicApplicationTrackingService.VerificationGenericFailureMessage,
                result.Message);
        }

        var challenge = Assert.Single(Challenges);
        Assert.Equal(0, challenge.AttemptCount);
    }

    [Fact]
    public async Task Verify_ExpiredChallenge_FailsEvenWithCorrectCode_NoAttemptRecorded()
    {
        SeedChallenge(
            code: "424242",
            createdAtUtc: DateTime.UtcNow.AddMinutes(-16));

        var result = await _service.VerifyAsync(Verify("424242"));

        Assert.False(result.Success);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationGenericFailureMessage,
            result.Message);

        var challenge = Assert.Single(Challenges);
        Assert.Equal(0, challenge.AttemptCount);
        Assert.Null(challenge.ConsumedAtUtc);
    }

    [Fact]
    public async Task Verify_ConsumedChallenge_IsNotReusable()
    {
        var request = await _service.RequestChallengeAsync(Request());
        AssertGenericAccepted(request);

        var code = ExtractCode(Assert.Single(_email.SentMessages));

        var first = await _service.VerifyAsync(Verify(code));
        Assert.True(first.Success);

        var second = await _service.VerifyAsync(Verify(code));
        Assert.False(second.Success);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationGenericFailureMessage,
            second.Message);
    }

    [Fact]
    public async Task Verify_SupersededChallenge_OlderCodeFails_NewerCodeSucceeds()
    {
        var older = SeedChallenge(
            code: "111111",
            createdAtUtc: DateTime.UtcNow.AddMinutes(-2));
        var newer = SeedChallenge(
            code: "222222",
            createdAtUtc: DateTime.UtcNow.AddMinutes(-1));

        var olderResult = await _service.VerifyAsync(Verify("111111"));
        Assert.False(olderResult.Success);

        Assert.Null(older.ConsumedAtUtc);

        var newerResult = await _service.VerifyAsync(Verify("222222"));
        Assert.True(newerResult.Success);
    }

    [Fact]
    public async Task Verify_SameTimestamp_HighestIdWins()
    {
        var stamp = DateTime.UtcNow.AddMinutes(-1);

        var lowerId = SeedChallenge(code: "555555", createdAtUtc: stamp);
        var higherId = SeedChallenge(code: "666666", createdAtUtc: stamp);

        Assert.True(higherId.Id > lowerId.Id);

        var lowerResult = await _service.VerifyAsync(Verify("555555"));
        Assert.False(lowerResult.Success);
        Assert.Null(lowerId.ConsumedAtUtc);

        var higherResult = await _service.VerifyAsync(Verify("666666"));
        Assert.True(higherResult.Success);
    }

    [Fact]
    public async Task Verify_DeliveryFailedChallenge_FailsEvenWithCorrectCode()
    {
        SeedChallenge(
            code: "777777",
            createdAtUtc: DateTime.UtcNow,
            deliveryFailedAtUtc: DateTime.UtcNow);

        var result = await _service.VerifyAsync(Verify("777777"));

        Assert.False(result.Success);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationGenericFailureMessage,
            result.Message);

        var challenge = Assert.Single(Challenges);
        Assert.Equal(0, challenge.AttemptCount);
        Assert.Null(challenge.ConsumedAtUtc);
    }

    [Fact]
    public async Task Verify_Lockout_AfterFiveFailedAttempts_CorrectCodeRejected()
    {
        SeedChallenge(
            code: "888888",
            createdAtUtc: DateTime.UtcNow);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failed = await _service.VerifyAsync(Verify("000000"));
            Assert.False(failed.Success);
            Assert.Equal(
                PublicApplicationTrackingService.VerificationGenericFailureMessage,
                failed.Message);
        }

        var challenge = Assert.Single(Challenges);
        Assert.Equal(5, challenge.AttemptCount);

        // Lockout: even the correct code must now fail.
        var lockedOut = await _service.VerifyAsync(Verify("888888"));
        Assert.False(lockedOut.Success);

        // Further attempts never push the counter past the limit.
        var sixth = await _service.VerifyAsync(Verify("000000"));
        Assert.False(sixth.Success);

        var fresh = Assert.Single(Challenges);
        Assert.Equal(5, fresh.AttemptCount);
        Assert.Null(fresh.ConsumedAtUtc);
    }

    [Fact]
    public async Task Verify_LeadingZeroCode_Succeeds()
    {
        SeedChallenge(
            code: "000123",
            createdAtUtc: DateTime.UtcNow);

        var result = await _service.VerifyAsync(Verify("000123"));

        Assert.True(result.Success);
        Assert.Equal(
            PublicApplicationTrackingService.VerificationSuccessMessage,
            result.Message);
    }
}
