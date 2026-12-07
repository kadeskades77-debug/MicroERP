namespace MicroERP.Application.Common.Interfaces;

/// <summary>
/// Coordinates exclusive in-process attendance operations (runtime seeding
/// and pending attendance-log processing) so they cannot overlap unsafely
/// within a single backend instance. All acquisition attempts fail fast:
/// they never wait, which makes deadlocks impossible even when the seeder
/// invokes the processor while holding the seeder lease (the nested call is
/// re-entrant for the seeder's own async flow).
/// </summary>
public interface IAttendanceOperationCoordinator
{
    /// <summary>
    /// True while a seeder operation holds the exclusive lease. Ingestion
    /// paths consult this flag to avoid overlapping an active seeder run.
    /// </summary>
    bool IsSeederRunning { get; }

    /// <summary>
    /// Tries to acquire the exclusive seeder lease for the current async
    /// flow. Returns <c>null</c> when any other attendance operation
    /// already holds the lease. Nested calls from within an active seeder
    /// flow receive a re-entrant (no-op) lease instead of deadlocking.
    /// </summary>
    IDisposable? TryEnterSeeder();

    /// <summary>
    /// Tries to enter a processing operation for the current async flow.
    /// Returns <c>null</c> when any other attendance operation already
    /// holds the lease (fail-fast; never waits).
    /// </summary>
    IDisposable? TryEnterProcessing();
}
