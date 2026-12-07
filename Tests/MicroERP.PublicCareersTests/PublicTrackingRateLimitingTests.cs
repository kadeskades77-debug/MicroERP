using System.Threading.RateLimiting;
using Micro_ERP.Controllers.Recruitment;
using MicroERP.API.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class PublicTrackingRateLimitingTests
{
    // =========================================================
    // Policy configuration
    // =========================================================

    [Fact]
    public void Configure_RegistersTrackingChallengeAndVerifyPolicies()
    {
        var options = new RateLimiterOptions();

        PublicRateLimiting.Configure(options);

        var policyNames = options.GetType()
            .GetProperty(
                "PolicyMap",
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)
            ?.GetValue(options) as System.Collections.IEnumerable;

        Assert.NotNull(policyNames);

        var names = policyNames
            .Cast<object>()
            .Select(x => x.GetType()
                .GetProperty("Key")
                ?.GetValue(x)?.ToString())
            .Where(x => x is not null)
            .ToList();

        Assert.Contains(PublicRateLimiting.TrackingChallengePolicyName, names!);
        Assert.Contains(PublicRateLimiting.TrackingVerifyPolicyName, names!);
    }

    [Fact]
    public void ApprovedTrackingLimits_AreUnchanged()
    {
        Assert.Equal(3, PublicRateLimiting.TrackingChallengePermitLimit);
        Assert.Equal(
            TimeSpan.FromMinutes(10),
            PublicRateLimiting.TrackingChallengeWindow);
        Assert.Equal(10, PublicRateLimiting.TrackingVerifyPermitLimit);
        Assert.Equal(
            TimeSpan.FromMinutes(10),
            PublicRateLimiting.TrackingVerifyWindow);
    }

    [Fact]
    public void TrackingPartitions_PartitionByRemoteIp()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress =
            System.Net.IPAddress.Parse("203.0.113.10");

        var otherContext = new DefaultHttpContext();
        otherContext.Connection.RemoteIpAddress =
            System.Net.IPAddress.Parse("198.51.100.7");

        var challengePartition =
            PublicRateLimiting.CreateTrackingChallengePartition(context);
        var otherChallengePartition =
            PublicRateLimiting.CreateTrackingChallengePartition(otherContext);
        var verifyPartition =
            PublicRateLimiting.CreateTrackingVerifyPartition(context);
        var otherVerifyPartition =
            PublicRateLimiting.CreateTrackingVerifyPartition(otherContext);

        Assert.Equal("203.0.113.10", challengePartition.PartitionKey);
        Assert.Equal("203.0.113.10", verifyPartition.PartitionKey);
        Assert.NotEqual(
            challengePartition.PartitionKey,
            otherChallengePartition.PartitionKey);
        Assert.NotEqual(
            verifyPartition.PartitionKey,
            otherVerifyPartition.PartitionKey);
    }

    // =========================================================
    // Deterministic limiter behaviour (no sleeps)
    // =========================================================

    [Fact]
    public async Task TrackingChallengeLimiter_AllowsThreePermits_ThenRejects()
    {
        var limiter = new FixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = PublicRateLimiting.TrackingChallengePermitLimit,
                Window = PublicRateLimiting.TrackingChallengeWindow,
                QueueLimit = 0,
                AutoReplenishment = false
            });

        for (var i = 0; i < PublicRateLimiting.TrackingChallengePermitLimit; i++)
        {
            using var lease = await limiter.AcquireAsync();
            Assert.True(lease.IsAcquired);
        }

        using var rejected = await limiter.AcquireAsync();
        Assert.False(rejected.IsAcquired);
    }

    [Fact]
    public async Task TrackingVerifyLimiter_AllowsTenPermits_ThenRejects()
    {
        var limiter = new FixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = PublicRateLimiting.TrackingVerifyPermitLimit,
                Window = PublicRateLimiting.TrackingVerifyWindow,
                QueueLimit = 0,
                AutoReplenishment = false
            });

        for (var i = 0; i < PublicRateLimiting.TrackingVerifyPermitLimit; i++)
        {
            using var lease = await limiter.AcquireAsync();
            Assert.True(lease.IsAcquired);
        }

        using var rejected = await limiter.AcquireAsync();
        Assert.False(rejected.IsAcquired);
    }

    // =========================================================
    // Policy attachment on endpoints
    // =========================================================

    [Fact]
    public void RequestTrackingChallengeEndpoint_AppliesTrackingChallengePolicy()
    {
        var method = typeof(PublicJobPortalController)
            .GetMethod(nameof(PublicJobPortalController.RequestTrackingChallenge))!;

        var attribute = method
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
            .Cast<EnableRateLimitingAttribute>()
            .Single();

        Assert.Equal(
            PublicRateLimiting.TrackingChallengePolicyName,
            attribute.PolicyName);
    }

    [Fact]
    public void VerifyTrackingChallengeEndpoint_AppliesTrackingVerifyPolicy()
    {
        var method = typeof(PublicJobPortalController)
            .GetMethod(nameof(PublicJobPortalController.VerifyTrackingChallenge))!;

        var attribute = method
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
            .Cast<EnableRateLimitingAttribute>()
            .Single();

        Assert.Equal(
            PublicRateLimiting.TrackingVerifyPolicyName,
            attribute.PolicyName);
    }
}
