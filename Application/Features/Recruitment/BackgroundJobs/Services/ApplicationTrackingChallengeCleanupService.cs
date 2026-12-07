using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Recruitment.BackgroundJobs;
using MicroERP.Domin.Entities.Recruitment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MicroERP.Application.Features.Recruitment.BackgroundJobs.Services;

/// <summary>
/// Deletes tracking challenges that expired more than
/// <see cref="RetentionDays"/> days ago. Unexpired challenges are never
/// touched; consumed and delivery-failed records follow the same
/// expiry-anchored retention rule. Deletion is bounded per batch, uses
/// UTC throughout, ignores the soft-delete filter so retired rows are
/// reclaimed too, and is idempotent.
/// </summary>
public class ApplicationTrackingChallengeCleanupService
    : IApplicationTrackingChallengeCleanupService
{
    internal const int RetentionDays = 30;

    internal const int BatchSize = 500;

    private readonly IApplicationDbContext _context;

    private readonly ILogger<ApplicationTrackingChallengeCleanupService> _logger;

    public ApplicationTrackingChallengeCleanupService(
        IApplicationDbContext context,
        ILogger<ApplicationTrackingChallengeCleanupService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<int> CleanupExpiredChallengesAsync(
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);

        var totalDeleted = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var ids = await _context
                .Set<ApplicationTrackingChallenge>()
                .IgnoreQueryFilters()
                .Where(x => x.ExpiresAtUtc < cutoff)
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            if (ids.Count == 0)
            {
                break;
            }

            var batch = await _context
                .Set<ApplicationTrackingChallenge>()
                .IgnoreQueryFilters()
                .Where(x => ids.Contains(x.Id))
                .ToListAsync(cancellationToken);

            _context
                .Set<ApplicationTrackingChallenge>()
                .RemoveRange(batch);

            totalDeleted += await _context.SaveChangesAsync(
                cancellationToken);

            if (ids.Count < BatchSize)
            {
                break;
            }
        }

        _logger.LogInformation(
            "Tracking challenge cleanup removed {Count} record(s) past the {RetentionDays}-day retention window.",
            totalDeleted,
            RetentionDays);

        return totalDeleted;
    }
}
