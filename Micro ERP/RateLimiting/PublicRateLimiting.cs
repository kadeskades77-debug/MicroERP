using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace MicroERP.API.RateLimiting;

/// <summary>
/// Rate-limit policies for the anonymous Public Job Portal endpoints.
/// Process-local only (in-memory limiter); not distributed across replicas.
/// Partition key is the connection remote IP; forwarded headers are NOT
/// trusted because no trusted-proxy configuration exists.
/// </summary>
public static class PublicRateLimiting
{
    public const string ApplyPolicyName = "public-apply";

    public const string ReadPolicyName = "public-read";

    public const string TrackingChallengePolicyName =
        "public-tracking-challenge";

    public const string TrackingVerifyPolicyName =
        "public-tracking-verify";

    public const int ApplyPermitLimit = 5;

    public static readonly TimeSpan ApplyWindow =
        TimeSpan.FromMinutes(10);

    public const int ReadPermitLimit = 120;

    public static readonly TimeSpan ReadWindow =
        TimeSpan.FromMinutes(1);

    public const int TrackingChallengePermitLimit = 3;

    public static readonly TimeSpan TrackingChallengeWindow =
        TimeSpan.FromMinutes(10);

    public const int TrackingVerifyPermitLimit = 10;

    public static readonly TimeSpan TrackingVerifyWindow =
        TimeSpan.FromMinutes(10);

    public const string RejectionMessage =
        "Too many requests. Please try again later.";

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode =
            StatusCodes.Status429TooManyRequests;

        options.OnRejected = WriteRejectionAsync;

        options.AddPolicy<string>(
            ApplyPolicyName,
            CreateApplyPartition);

        options.AddPolicy<string>(
            ReadPolicyName,
            CreateReadPartition);

        options.AddPolicy<string>(
            TrackingChallengePolicyName,
            CreateTrackingChallengePartition);

        options.AddPolicy<string>(
            TrackingVerifyPolicyName,
            CreateTrackingVerifyPartition);
    }

    public static RateLimitPartition<string> CreateApplyPartition(
        HttpContext context)
    {
        return RateLimitPartition.GetFixedWindowLimiter(
            GetPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = ApplyPermitLimit,
                Window = ApplyWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    public static RateLimitPartition<string> CreateReadPartition(
        HttpContext context)
    {
        return RateLimitPartition.GetFixedWindowLimiter(
            GetPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = ReadPermitLimit,
                Window = ReadWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    public static RateLimitPartition<string> CreateTrackingChallengePartition(
        HttpContext context)
    {
        return RateLimitPartition.GetFixedWindowLimiter(
            GetPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = TrackingChallengePermitLimit,
                Window = TrackingChallengeWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    public static RateLimitPartition<string> CreateTrackingVerifyPartition(
        HttpContext context)
    {
        return RateLimitPartition.GetFixedWindowLimiter(
            GetPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = TrackingVerifyPermitLimit,
                Window = TrackingVerifyWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    public static string GetPartitionKey(HttpContext context)
    {
        return context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";
    }

    public static ValueTask WriteRejectionAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;

        response.StatusCode =
            StatusCodes.Status429TooManyRequests;

        response.ContentType = "application/json";

        var payload = JsonSerializer.Serialize(new
        {
            success = false,
            message = RejectionMessage,
            data = (object?)null,
            requiresConfirmation = false
        });

        return new ValueTask(
            response.WriteAsync(payload, cancellationToken));
    }
}
