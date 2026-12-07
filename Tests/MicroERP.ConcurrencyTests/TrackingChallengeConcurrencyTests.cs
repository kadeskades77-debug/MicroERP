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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;

namespace MicroERP.ConcurrencyTests;

// SQL Server evidence for the D3 conditional-UPDATE guarantees:
// single-winner consumption, attempt-count cap, and supersession under
// concurrent requests. Uses the shared disposable LocalDB test database.
[Collection("SqlServerTests")]
public sealed class TrackingChallengeConcurrencyTests
    : IClassFixture<TestEnvironment>
{
    // Base64 of the bytes 0..31 (32-byte development-only test key).
    private const string TestHmacKey =
        "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    private static readonly byte[] TestKeyBytes =
        Convert.FromBase64String(TestHmacKey);

    private readonly TestEnvironment _environment;

    private readonly ITestOutputHelper _output;

    public TrackingChallengeConcurrencyTests(
        TestEnvironment environment,
        ITestOutputHelper output)
    {
        _environment = environment;
        _output = output;
    }

    // =========================================================
    // Test doubles (local to this project)
    // =========================================================

    private sealed class TrackingEmailStub : IEmailService
    {
        public List<EmailMessage> SentMessages { get; } = new();

        public Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            SentMessages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed record SeededApplication(int Id, string Reference, string Email);

    private static PublicApplicationTrackingService CreateService(
        ApplicationDbContext context,
        IEmailService email)
    {
        return new PublicApplicationTrackingService(
            context,
            email,
            new UnitOfWork(context),
            Options.Create(new TrackingSecurityOptions { HmacKey = TestHmacKey }),
            NullLogger<PublicApplicationTrackingService>.Instance);
    }

    private static async Task<SeededApplication> SeedApplicationAsync(
        ApplicationDbContext context,
        string tag)
    {
        var department = await SeedHelper.CreateDepartmentAsync(context, tag);
        var position = await SeedHelper.CreatePositionAsync(
            context, tag, PositionAssignmentType.SingleCompanyWide);
        var vacancy = await SeedHelper.CreateVacancyAsync(
            context, department, position, 1, tag);

        var email = $"c-{tag}@example.com";

        var candidate = new Candidate
        {
            FullName = $"Candidate {tag}",
            Email = email,
            Source = CandidateSource.Direct
        };

        context.Candidates.Add(candidate);
        await context.SaveChangesAsync();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            Reference = $"APP-{tag}",
            Status = ApplicationStatus.Submitted,
            AppliedOn = DateTime.UtcNow.AddDays(-2)
        };

        context.JobApplications.Add(application);
        await context.SaveChangesAsync();

        return new SeededApplication(application.Id, application.Reference!, email);
    }

    private static string ExtractCode(EmailMessage message)
    {
        var match = Regex.Match(message.Body, @"\b(\d{6})\b");
        Assert.True(match.Success, "Expected a six-digit code in the email body.");
        return match.Groups[1].Value;
    }

    private static byte[] ComputeExpectedHash(byte[] salt, string code)
    {
        var codeBytes = Encoding.UTF8.GetBytes(code);
        var material = new byte[salt.Length + codeBytes.Length];
        Buffer.BlockCopy(salt, 0, material, 0, salt.Length);
        Buffer.BlockCopy(codeBytes, 0, material, salt.Length, codeBytes.Length);
        return HMACSHA256.HashData(TestKeyBytes, material);
    }

    private static PublicTrackingChallengeVerifyDto VerifyDto(
        SeededApplication seeded,
        string code)
    {
        return new PublicTrackingChallengeVerifyDto
        {
            ApplicationReference = seeded.Reference,
            Email = seeded.Email,
            Code = code
        };
    }

    // =========================================================
    // A. Concurrent verification: exactly one winner, consume once
    // =========================================================

    [Fact]
    public async Task ConcurrentVerification_ExactlyOneCallerWins_ConsumesOnce()
    {
        await using var setup = _environment.CreateActor();
        var seeded = await SeedApplicationAsync(setup.Context, SeedHelper.NextTag());

        var requestEmail = new TrackingEmailStub();
        var requestService = CreateService(setup.Context, requestEmail);

        var requestResult = await requestService.RequestChallengeAsync(
            new PublicTrackingChallengeRequestDto
            {
                ApplicationReference = seeded.Reference,
                Email = seeded.Email
            });

        Assert.True(requestResult.Success);
        Assert.True(requestResult.RequiresConfirmation);

        var code = ExtractCode(Assert.Single(requestEmail.SentMessages));

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var service1 = CreateService(actor1.Context, new TrackingEmailStub());
        var service2 = CreateService(actor2.Context, new TrackingEmailStub());

        var outcomes = await ConcurrencyGate.RunConcurrently(
            () => service1.VerifyAsync(VerifyDto(seeded, code)),
            () => service2.VerifyAsync(VerifyDto(seeded, code)));

        var successes = outcomes.Count(o => o.Value.Success);
        var failures = outcomes.Count(o => !o.Value.Success);

        _output.WriteLine(
            $"verify race: op1={outcomes[0].Value.Success} ({outcomes[0].ElapsedMs}ms), " +
            $"op2={outcomes[1].Value.Success} ({outcomes[1].ElapsedMs}ms)");

        Assert.Equal(1, successes);
        Assert.Equal(1, failures);

        await using var inspect = _environment.CreateActor();
        var challenge = await inspect.Context.Set<ApplicationTrackingChallenge>()
            .SingleAsync(x => x.JobApplicationId == seeded.Id);

        Assert.NotNull(challenge.ConsumedAtUtc);
    }

    // =========================================================
    // B. Concurrent failed attempts: attempt count capped at five
    // =========================================================

    [Fact]
    public async Task ConcurrentFailedAttempts_CannotExceedFive_CorrectCodeLockedOut()
    {
        await using var setup = _environment.CreateActor();
        var seeded = await SeedApplicationAsync(setup.Context, SeedHelper.NextTag());

        const string code = "424242";
        const string wrongCode = "111111";

        var salt = RandomNumberGenerator.GetBytes(16);
        setup.Context.Set<ApplicationTrackingChallenge>().Add(
            new ApplicationTrackingChallenge
            {
                JobApplicationId = seeded.Id,
                SecretHash = ComputeExpectedHash(salt, code),
                Salt = salt,
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(15),
                AttemptCount = 0
            });
        await setup.Context.SaveChangesAsync();

        var actors = new List<TestActor>();

        try
        {
            var operations =
                new List<Func<Task<Result<PublicApplicationStatusDto>>>>();

            for (var i = 0; i < 8; i++)
            {
                var actor = _environment.CreateActor();
                actors.Add(actor);

                var service = CreateService(actor.Context, new TrackingEmailStub());
                var dto = VerifyDto(seeded, wrongCode);

                operations.Add(() => service.VerifyAsync(dto));
            }

            var outcomes = await ConcurrencyGate.RunConcurrently(
                operations.ToArray());

            Assert.All(outcomes, o => Assert.False(o.Value.Success));

            await using var inspect = _environment.CreateActor();
            var fresh = await inspect.Context.Set<ApplicationTrackingChallenge>()
                .AsNoTracking()
                .SingleAsync(x => x.JobApplicationId == seeded.Id);

            _output.WriteLine($"attempts after race: {fresh.AttemptCount}");

            Assert.Equal(5, fresh.AttemptCount);

            // Lockout: even the correct code must fail now.
            var lockedOut = await CreateService(
                    inspect.Context, new TrackingEmailStub())
                .VerifyAsync(VerifyDto(seeded, code));

            Assert.False(lockedOut.Success);
            Assert.Equal(
                "The verification code is invalid or has expired.",
                lockedOut.Message);

            var after = await inspect.Context.Set<ApplicationTrackingChallenge>()
                .AsNoTracking()
                .SingleAsync(x => x.JobApplicationId == seeded.Id);

            Assert.Equal(5, after.AttemptCount);
            Assert.Null(after.ConsumedAtUtc);
        }
        finally
        {
            foreach (var actor in actors)
            {
                await actor.DisposeAsync();
            }
        }
    }

    // =========================================================
    // C. Concurrent requests: exactly one code remains verifiable
    // =========================================================

    [Fact]
    public async Task ConcurrentRequests_ExactlyOneCodeRemainsVerifiable()
    {
        await using var setup = _environment.CreateActor();
        var seeded = await SeedApplicationAsync(setup.Context, SeedHelper.NextTag());

        await using var actor1 = _environment.CreateActor();
        await using var actor2 = _environment.CreateActor();

        var email1 = new TrackingEmailStub();
        var email2 = new TrackingEmailStub();

        var service1 = CreateService(actor1.Context, email1);
        var service2 = CreateService(actor2.Context, email2);

        var request1 = new PublicTrackingChallengeRequestDto
        {
            ApplicationReference = seeded.Reference,
            Email = seeded.Email
        };

        var request2 = new PublicTrackingChallengeRequestDto
        {
            ApplicationReference = seeded.Reference,
            Email = seeded.Email
        };

        var requestOutcomes = await ConcurrencyGate.RunConcurrently(
            () => service1.RequestChallengeAsync(request1),
            () => service2.RequestChallengeAsync(request2));

        // Every request outcome is the same generic acceptance, whether
        // the challenge was created or blocked by the cooldown.
        Assert.All(requestOutcomes, o =>
        {
            Assert.True(o.Value.Success);
            Assert.True(o.Value.RequiresConfirmation);
        });

        await using var inspect = _environment.CreateActor();
        var challengeCount = await inspect.Context
            .Set<ApplicationTrackingChallenge>()
            .CountAsync(x => x.JobApplicationId == seeded.Id);

        _output.WriteLine($"challenges created: {challengeCount}");
        Assert.InRange(challengeCount, 1, 2);

        var codes = new List<string>();

        if (email1.SentMessages.Count == 1)
        {
            codes.Add(ExtractCode(email1.SentMessages[0]));
        }

        if (email2.SentMessages.Count == 1)
        {
            codes.Add(ExtractCode(email2.SentMessages[0]));
        }

        Assert.NotEmpty(codes);
        Assert.Equal(challengeCount, codes.Count);

        var successes = 0;

        foreach (var code in codes)
        {
            await using var verifier = _environment.CreateActor();

            var result = await CreateService(
                    verifier.Context, new TrackingEmailStub())
                .VerifyAsync(VerifyDto(seeded, code));

            if (result.Success)
            {
                successes++;
            }
        }

        _output.WriteLine(
            $"verifiable codes: {successes} of {codes.Count}");

        Assert.Equal(1, successes);
    }
}
