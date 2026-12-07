using System.Text.Json;
using System.Threading.RateLimiting;
using Micro_ERP.Controllers.Recruitment;
using MicroERP.API.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class PublicRateLimitingTests
{
    // =========================================================
    // Policy configuration
    // =========================================================

    [Fact]
    public void Configure_SetsControlledRejectionStatusAndHandler()
    {
        var options = new RateLimiterOptions();

        PublicRateLimiting.Configure(options);

        Assert.Equal(StatusCodes.Status429TooManyRequests,
            options.RejectionStatusCode);
        Assert.NotNull(options.OnRejected);
    }

    [Fact]
    public void Configure_RegistersApplyAndReadPolicies()
    {
        var options = new RateLimiterOptions();

        PublicRateLimiting.Configure(options);

        var policyNames = options.GetType()
            .GetProperty("PolicyMap",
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

        Assert.Contains(PublicRateLimiting.ApplyPolicyName, names!);
        Assert.Contains(PublicRateLimiting.ReadPolicyName, names!);
    }

    [Fact]
    public void ApplyAndReadPartitions_PartitionByRemoteIp()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress =
            System.Net.IPAddress.Parse("203.0.113.10");

        var otherContext = new DefaultHttpContext();
        otherContext.Connection.RemoteIpAddress =
            System.Net.IPAddress.Parse("198.51.100.7");

        var applyPartition =
            PublicRateLimiting.CreateApplyPartition(context);
        var otherApplyPartition =
            PublicRateLimiting.CreateApplyPartition(otherContext);
        var readPartition =
            PublicRateLimiting.CreateReadPartition(context);

        Assert.Equal("203.0.113.10", applyPartition.PartitionKey);
        Assert.Equal("203.0.113.10", readPartition.PartitionKey);
        Assert.NotEqual(
            applyPartition.PartitionKey,
            otherApplyPartition.PartitionKey);
    }

    // =========================================================
    // Deterministic limiter behaviour (no sleeps)
    // =========================================================

    [Fact]
    public async Task ApplyLimiter_AllowsConfiguredPermits_ThenRejects()
    {
        var limiter = new FixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = PublicRateLimiting.ApplyPermitLimit,
                Window = PublicRateLimiting.ApplyWindow,
                QueueLimit = 0,
                AutoReplenishment = false
            });

        for (var i = 0; i < PublicRateLimiting.ApplyPermitLimit; i++)
        {
            using var lease = await limiter.AcquireAsync();
            Assert.True(lease.IsAcquired);
        }

        using var rejected = await limiter.AcquireAsync();
        Assert.False(rejected.IsAcquired);
    }

    // =========================================================
    // Rejection response
    // =========================================================

    [Fact]
    public async Task WriteRejectionAsync_WritesControlledNonSensitiveBody()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var rejectedContext = new OnRejectedContext
        {
            HttpContext = context,
            Lease = new FakeRateLimitLease()
        };

        await PublicRateLimiting.WriteRejectionAsync(
            rejectedContext,
            CancellationToken.None);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();

        Assert.Equal(
            StatusCodes.Status429TooManyRequests,
            context.Response.StatusCode);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(
            PublicRateLimiting.RejectionMessage,
            root.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("data").ValueKind);

        // The rejection must not disclose whether any credential,
        // reference, candidate or application exists.
        Assert.DoesNotContain("reference", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("application", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("candidate", body, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeRateLimitLease : RateLimitLease
    {
        public override IEnumerable<string> MetadataNames =>
            Array.Empty<string>();

        public override bool TryGetMetadata(
            string metadataName,
            out object? metadata)
        {
            metadata = null;
            return false;
        }

        public override bool IsAcquired => false;
    }

    // =========================================================
    // Policy attachment on endpoints
    // =========================================================

    [Fact]
    public void PublicVacancyEndpoints_ApplyReadPolicy()
    {
        var listMethod = typeof(PublicJobPortalController)
            .GetMethod(nameof(PublicJobPortalController.GetVacancies))!;

        var detailMethod = typeof(PublicJobPortalController)
            .GetMethod(nameof(PublicJobPortalController.GetVacancy))!;

        var listAttribute = listMethod
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
            .Cast<EnableRateLimitingAttribute>()
            .Single();

        var detailAttribute = detailMethod
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
            .Cast<EnableRateLimitingAttribute>()
            .Single();

        Assert.Equal(PublicRateLimiting.ReadPolicyName, listAttribute.PolicyName);
        Assert.Equal(PublicRateLimiting.ReadPolicyName, detailAttribute.PolicyName);
    }

    [Fact]
    public void PublicSubmitApplication_AppliesApplyPolicy()
    {
        var method = typeof(PublicJobPortalController)
            .GetMethod(nameof(PublicJobPortalController.SubmitApplication))!;

        var attribute = method
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false)
            .Cast<EnableRateLimitingAttribute>()
            .Single();

        Assert.Equal(PublicRateLimiting.ApplyPolicyName, attribute.PolicyName);
    }

    [Fact]
    public void InternalJobApplicationController_DoesNotAttachPublicPolicies()
    {
        var methods = typeof(JobApplicationController)
            .GetMethods()
            .Where(m => m.IsPublic && m.DeclaringType == typeof(JobApplicationController));

        foreach (var method in methods)
        {
            var attributes = method
                .GetCustomAttributes(typeof(EnableRateLimitingAttribute), false);

            Assert.Empty(attributes);
        }
    }
}
