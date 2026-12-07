using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MicroERP.Application.Common.Email.DTOs;
using MicroERP.Application.Common.Email.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Security;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Services;

/// <summary>
/// Public application-tracking challenge request and verification.
///
/// Privacy contract: every application-existence outcome of the request
/// endpoint produces the same externally observable response, and every
/// verification failure produces one generic failure response, so callers
/// cannot enumerate references, emails, or applications.
///
/// Cryptography: a six-digit CSPRNG code is never persisted or logged;
/// only HMAC-SHA-256(key, salt || code) is stored (D1 SecretHash/Salt).
/// Verification uses constant-time comparison. On SQL Server, attempt
/// counting and single-use consumption use conditional UPDATE statements
/// guarded against expiry, delivery failure, lockout, and supersession.
/// </summary>
public class PublicApplicationTrackingService : IPublicApplicationTrackingService
{
    // -------------------------------------------------
    // Approved policies
    // -------------------------------------------------

    internal const int CodeDigits = 6;

    internal const int CodeValueRange = 1_000_000;

    internal static readonly TimeSpan ChallengeLifetime =
        TimeSpan.FromMinutes(15);

    internal static readonly TimeSpan ResendCooldown =
        TimeSpan.FromSeconds(60);

    internal const int MaxVerificationAttempts = 5;

    internal const int SaltLength = 16;

    internal const int SecretHashLength = 32;

    // -------------------------------------------------
    // Generic, non-enumerating messages
    // -------------------------------------------------

    public const string RequestValidationMessage =
        "A valid application reference and email are required.";

    public const string RequestGenericMessage =
        "If the application reference and email match an application, " +
        "a verification code has been sent to the email address on file.";

    public const string VerificationGenericFailureMessage =
        "The verification code is invalid or has expired.";

    public const string VerificationSuccessMessage =
        "Application status retrieved successfully.";

    internal const string VerificationEmailSubject =
        "Your application verification code";

    private readonly IApplicationDbContext _context;

    private readonly IEmailService _emailService;

    private readonly IUnitOfWork _unitOfWork;

    private readonly IOptions<TrackingSecurityOptions> _options;

    private readonly ILogger<PublicApplicationTrackingService> _logger;

    public PublicApplicationTrackingService(
        IApplicationDbContext context,
        IEmailService emailService,
        IUnitOfWork unitOfWork,
        IOptions<TrackingSecurityOptions> options,
        ILogger<PublicApplicationTrackingService> logger)
    {
        _context = context;
        _emailService = emailService;
        _unitOfWork = unitOfWork;
        _options = options;
        _logger = logger;
    }

    // =========================================================
    // D2 — Challenge request
    // =========================================================

    public async Task<Result<PublicTrackingChallengeRequestResultDto>> RequestChallengeAsync(
        PublicTrackingChallengeRequestDto dto,
        CancellationToken cancellationToken = default)
    {
        var reference = dto?.ApplicationReference?.Trim();
        var email = NormalizeEmail(dto?.Email);

        if (!IsValidEmail(email))
        {
            return Result<PublicTrackingChallengeRequestResultDto>.Failure(
                RequestValidationMessage);
        }

        // Fail closed before any database access when the key is missing
        // or invalid. Never falls back to a default or derived key.
        var key = GetHmacKey();

        var application = await FindApplicationAsync(reference!, cancellationToken);

        if (application is null ||
            NormalizeEmail(application.Candidate?.Email) != email)
        {
            return GenericRequestAccepted();
        }

        string? codeToDeliver = null;
        var challengeId = 0;

        // Cooldown check and insert are one unit of work so the new
        // challenge is persisted atomically before any delivery attempt.
        await _unitOfWork.ExecuteAsync(async () =>
        {
            var now = DateTime.UtcNow;

            var newest = await GetNewestChallengeAsync(
                application.Id,
                cancellationToken);

            if (newest is not null &&
                newest.CreatedAtUtc > now - ResendCooldown)
            {
                // Resend cooldown: silently drop the request. The generic
                // response is identical to every other outcome.
                return;
            }

            var code = GenerateCode();

            var salt = RandomNumberGenerator.GetBytes(SaltLength);

            var challenge = new ApplicationTrackingChallenge
            {
                JobApplicationId = application.Id,
                SecretHash = ComputeSecretHash(key, salt, code),
                Salt = salt,
                CreatedAtUtc = now,
                ExpiresAtUtc = now + ChallengeLifetime,
                AttemptCount = 0
            };

            _context.Set<ApplicationTrackingChallenge>().Add(challenge);

            await _context.SaveChangesAsync(cancellationToken);

            challengeId = challenge.Id;
            codeToDeliver = code;
        }, cancellationToken);

        if (challengeId == 0)
        {
            // Cooldown blocked the request; nothing was persisted.
            return GenericRequestAccepted();
        }

        // Delivery is attempted only after the challenge is committed.
        try
        {
            await _emailService.SendAsync(
                new EmailMessage
                {
                    To = application.Candidate!.Email!,
                    Subject = VerificationEmailSubject,
                    Body = BuildVerificationEmailBody(codeToDeliver!),
                    IsHtml = false
                },
                cancellationToken);

            _logger.LogInformation(
                "Tracking challenge created and delivered for application {ApplicationId}.",
                application.Id);
        }
        catch (Exception ex)
        {
            // A challenge the applicant never received must never verify.
            await MarkDeliveryFailedAsync(
                challengeId,
                DateTime.UtcNow,
                cancellationToken);

            _logger.LogWarning(
                "Tracking challenge email delivery failed for application {ApplicationId} ({ExceptionType}).",
                application.Id,
                ex.GetType().Name);
        }

        return GenericRequestAccepted();
    }

    // =========================================================
    // D3 — Verification
    // =========================================================

    public async Task<Result<PublicApplicationStatusDto>> VerifyAsync(
        PublicTrackingChallengeVerifyDto dto,
        CancellationToken cancellationToken = default)
    {
        // One generic failure for every failure mode so the response
        // never discloses which condition occurred.
        var reference = dto?.ApplicationReference?.Trim();
        var email = NormalizeEmail(dto?.Email);
        var code = dto?.Code?.Trim();

        if (string.IsNullOrWhiteSpace(reference) ||
            !IsValidEmail(email) ||
            !IsSixDigitCode(code))
        {
            return VerificationFailed();
        }

        var key = GetHmacKey();

        var application = await FindApplicationAsync(reference, cancellationToken);

        if (application is null ||
            NormalizeEmail(application.Candidate?.Email) != email)
        {
            return VerificationFailed();
        }

        var now = DateTime.UtcNow;

        // Only the newest challenge for the application is verifiable;
        // earlier challenges are superseded by this lookup.
        var challenge = await GetNewestChallengeAsync(
            application.Id,
            cancellationToken);

        if (challenge is null ||
            challenge.DeliveryFailedAtUtc is not null ||
            challenge.ConsumedAtUtc is not null ||
            challenge.ExpiresAtUtc <= now ||
            challenge.AttemptCount >= MaxVerificationAttempts)
        {
            return VerificationFailed();
        }

        var computed = ComputeSecretHash(key, challenge.Salt, code);

        if (!CryptographicOperations.FixedTimeEquals(
                challenge.SecretHash,
                computed))
        {
            await TryRecordFailedAttemptAsync(
                challenge.Id,
                application.Id,
                challenge.CreatedAtUtc,
                now,
                cancellationToken);

            return VerificationFailed();
        }

        var consumed = await TryConsumeChallengeAsync(
            challenge.Id,
            application.Id,
            challenge.CreatedAtUtc,
            now,
            cancellationToken);

        if (!consumed)
        {
            return VerificationFailed();
        }

        var snapshot = await _context.JobApplications
            .AsNoTracking()
            .Where(x => x.Id == application.Id)
            .Select(x => new PublicApplicationStatusDto
            {
                ApplicationReference = x.Reference ?? string.Empty,
                VacancyTitleEn = x.JobVacancy.TitleEn,
                Status = x.Status,
                AppliedOn = x.AppliedOn
            })
            .SingleAsync(cancellationToken);

        _logger.LogInformation(
            "Tracking challenge verified for application {ApplicationId}.",
            application.Id);

        return Result<PublicApplicationStatusDto>.Succeeded(
            snapshot,
            VerificationSuccessMessage);
    }

    // =========================================================
    // Application lookup
    // =========================================================

    private async Task<JobApplication?> FindApplicationAsync(
        string reference,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        return await _context.JobApplications
            .AsNoTracking()
            .Where(x => x.Reference == reference)
            .Include(x => x.Candidate)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<ApplicationTrackingChallenge?> GetNewestChallengeAsync(
        int applicationId,
        CancellationToken cancellationToken)
    {
        return await _context
            .Set<ApplicationTrackingChallenge>()
            .Where(x => x.JobApplicationId == applicationId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    // =========================================================
    // Atomic operations (D3)
    // =========================================================

    private static bool IsRelationalProvider(
        IApplicationDbContext context)
    {
        return context.Database.ProviderName !=
            "Microsoft.EntityFrameworkCore.InMemory";
    }

    /// <summary>
    /// Consumes the challenge with a single conditional UPDATE on SQL
    /// Server. Success is acknowledged only when exactly one row was
    /// consumed, so concurrent requests cannot both succeed, the
    /// challenge cannot be reused, and a challenge superseded by a newer
    /// one (or expired, failed, or locked out) is never consumed.
    /// </summary>
    private async Task<bool> TryConsumeChallengeAsync(
        int challengeId,
        int applicationId,
        DateTime challengeCreatedAtUtc,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (IsRelationalProvider(_context))
        {
            var affected = await _context.Database
                .ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.[ApplicationTrackingChallenges]
                    SET ConsumedAtUtc = {now},
                        ModifiedOn = {now}
                    WHERE Id = {challengeId}
                      AND ConsumedAtUtc IS NULL
                      AND DeliveryFailedAtUtc IS NULL
                      AND ExpiresAtUtc > {now}
                      AND AttemptCount < {MaxVerificationAttempts}
                      AND NOT EXISTS (
                          SELECT 1
                          FROM dbo.[ApplicationTrackingChallenges] AS newer
                          WHERE newer.JobApplicationId = {applicationId}
                            AND (newer.CreatedAtUtc > {challengeCreatedAtUtc}
                                 OR (newer.CreatedAtUtc = {challengeCreatedAtUtc}
                                     AND newer.Id > {challengeId})))
                    """,
                    cancellationToken);

            return affected == 1;
        }

        // InMemory/test fallback: same predicates, no concurrency
        // guarantee. SQL Server conditional updates above are the
        // production concurrency control.
        var isNewerExists = await _context
            .Set<ApplicationTrackingChallenge>()
            .AnyAsync(
                x =>
                    x.JobApplicationId == applicationId &&
                    (x.CreatedAtUtc > challengeCreatedAtUtc ||
                     (x.CreatedAtUtc == challengeCreatedAtUtc &&
                      x.Id > challengeId)),
                cancellationToken);

        if (isNewerExists)
        {
            return false;
        }

        var current = await _context
            .Set<ApplicationTrackingChallenge>()
            .FirstOrDefaultAsync(
                x => x.Id == challengeId,
                cancellationToken);

        if (current is null ||
            current.ConsumedAtUtc is not null ||
            current.DeliveryFailedAtUtc is not null ||
            current.ExpiresAtUtc <= now ||
            current.AttemptCount >= MaxVerificationAttempts)
        {
            return false;
        }

        current.ConsumedAtUtc = now;
        current.ModifiedOn = now;

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Records one failed verification attempt with a conditional
    /// UPDATE so concurrent failures cannot exceed the attempt limit.
    /// </summary>
    private async Task TryRecordFailedAttemptAsync(
        int challengeId,
        int applicationId,
        DateTime challengeCreatedAtUtc,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (IsRelationalProvider(_context))
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.[ApplicationTrackingChallenges]
                SET AttemptCount = AttemptCount + 1,
                    ModifiedOn = {now}
                WHERE Id = {challengeId}
                  AND ConsumedAtUtc IS NULL
                  AND DeliveryFailedAtUtc IS NULL
                  AND ExpiresAtUtc > {now}
                  AND AttemptCount < {MaxVerificationAttempts}
                  AND NOT EXISTS (
                      SELECT 1
                      FROM dbo.[ApplicationTrackingChallenges] AS newer
                      WHERE newer.JobApplicationId = {applicationId}
                        AND (newer.CreatedAtUtc > {challengeCreatedAtUtc}
                             OR (newer.CreatedAtUtc = {challengeCreatedAtUtc}
                                 AND newer.Id > {challengeId})))
                """,
                cancellationToken);

            return;
        }

        var current = await _context
            .Set<ApplicationTrackingChallenge>()
            .FirstOrDefaultAsync(
                x => x.Id == challengeId,
                cancellationToken);

        if (current is null ||
            current.ConsumedAtUtc is not null ||
            current.DeliveryFailedAtUtc is not null ||
            current.ExpiresAtUtc <= now ||
            current.AttemptCount >= MaxVerificationAttempts)
        {
            return;
        }

        current.AttemptCount += 1;
        current.ModifiedOn = now;

        await _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Marks a challenge whose email delivery failed so it can never be
    /// consumed successfully.
    /// </summary>
    private async Task MarkDeliveryFailedAsync(
        int challengeId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (IsRelationalProvider(_context))
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.[ApplicationTrackingChallenges]
                SET DeliveryFailedAtUtc = {now},
                    ModifiedOn = {now}
                WHERE Id = {challengeId}
                  AND DeliveryFailedAtUtc IS NULL
                  AND ConsumedAtUtc IS NULL
                """,
                cancellationToken);

            return;
        }

        var current = await _context
            .Set<ApplicationTrackingChallenge>()
            .FirstOrDefaultAsync(
                x => x.Id == challengeId,
                cancellationToken);

        if (current is null ||
            current.DeliveryFailedAtUtc is not null ||
            current.ConsumedAtUtc is not null)
        {
            return;
        }

        current.DeliveryFailedAtUtc = now;
        current.ModifiedOn = now;

        await _context.SaveChangesAsync(cancellationToken);
    }

    // =========================================================
    // Cryptography and code generation
    // =========================================================

    /// <summary>
    /// Cryptographically secure six-digit numeric code, uniformly
    /// distributed over [0, 1000000) via the OS CSPRNG. Formatted as
    /// "D6" so leading zeroes are preserved.
    /// </summary>
    internal static string GenerateCode()
    {
        return FormatCode(
            RandomNumberGenerator.GetInt32(CodeValueRange));
    }

    internal static string FormatCode(int value)
    {
        return value.ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// HMAC-SHA-256(server key, salt || UTF8(code)). Only this digest is
    /// persisted; the plaintext code exists only in memory and in the
    /// delivery email.
    /// </summary>
    internal static byte[] ComputeSecretHash(
        byte[] key,
        byte[] salt,
        string code)
    {
        var codeBytes = Encoding.UTF8.GetBytes(code);

        var material = new byte[salt.Length + codeBytes.Length];

        Buffer.BlockCopy(salt, 0, material, 0, salt.Length);

        Buffer.BlockCopy(
            codeBytes,
            0,
            material,
            salt.Length,
            codeBytes.Length);

        return HMACSHA256.HashData(key, material);
    }

    private byte[] GetHmacKey()
    {
        if (!TrackingSecurityOptions.TryDecodeKey(
                _options.Value.HmacKey,
                out var key))
        {
            // Fail closed: never operate with a missing, short, or
            // malformed key. The message contains no key material.
            _logger.LogCritical(
                "Tracking security key (TrackingSecurity:HmacKey) is missing or invalid; the request was rejected.");

            throw new InvalidOperationException(
                "Tracking security configuration is invalid.");
        }

        return key;
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static Result<PublicTrackingChallengeRequestResultDto> GenericRequestAccepted()
    {
        return Result<PublicTrackingChallengeRequestResultDto>
            .ConfirmationRequired(
                null!,
                RequestGenericMessage);
    }

    private static Result<PublicApplicationStatusDto> VerificationFailed()
    {
        return Result<PublicApplicationStatusDto>.Failure(
            VerificationGenericFailureMessage);
    }

    private static bool IsSixDigitCode(string? code)
    {
        if (code is null || code.Length != CodeDigits)
        {
            return false;
        }

        foreach (var c in code)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidEmail(string? email)
    {
        return !string.IsNullOrWhiteSpace(email) &&
               email.Length <= 200 &&
               new EmailAddressAttribute().IsValid(email);
    }

    private static string? NormalizeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToLower();
    }

    private static string BuildVerificationEmailBody(string code)
    {
        return
            "Your verification code is: " + code + Environment.NewLine +
            Environment.NewLine +
            "This code expires in 15 minutes." + Environment.NewLine +
            "If you did not request this code, you can ignore this email.";
    }
}
