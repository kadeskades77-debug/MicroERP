namespace MicroERP.Application.Features.Recruitment.BackgroundJobs;

/// <summary>
/// Retention cleanup for public application-tracking challenges.
/// </summary>
public interface IApplicationTrackingChallengeCleanupService
{
    /// <summary>
    /// Removes challenge records whose expiry is older than the
    /// approved retention window, in bounded batches. Safe to rerun.
    /// Returns the number of records removed.
    /// </summary>
    Task<int> CleanupExpiredChallengesAsync(
        CancellationToken cancellationToken = default);
}
