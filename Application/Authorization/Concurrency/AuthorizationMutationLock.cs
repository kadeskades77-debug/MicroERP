using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Common.Interfaces;

namespace MicroERP.Application.Authorization.Concurrency;

// Shared transaction-scoped SQL Server application lock that serializes
// every authorization mutation path (direct user-group assignment,
// user-role assignment, and role-group linking) across all application
// instances that share the database.
//
// The lock is owned by the ambient transaction, so it is released
// automatically on both commit and rollback; no explicit release call
// exists by design. The resource name is a single global key: a lone
// resource makes lock ordering trivially deadlock-free among these
// operations, which is the property the three services rely on.
public static class AuthorizationMutationLock
{
    public const string ResourceName = "MicroERP:AuthZ:Mutations";

    public const int LockTimeoutMilliseconds = 5000;

    public const int MaxAttempts = 3;

    private const string SqlServerProviderName =
        "Microsoft.EntityFrameworkCore.SqlServer";

    // THROW error number used below for lock acquisition timeout.
    private const int LockTimeoutErrorNumber = 51000;

    // SQL Server deadlock victim error number.
    private const int DeadlockErrorNumber = 1205;

    // Acquires the exclusive transaction-owned application lock.
    // Must be called after BeginTransaction and before any validation
    // read that feeds a decision. No-ops on non SQL Server providers
    // (e.g. the InMemory provider used by unit tests).
    public static async Task AcquireAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(
                context.Database.ProviderName,
                SqlServerProviderName,
                StringComparison.Ordinal))
        {
            return;
        }

        // FormattableString overload parameterizes every interpolated
        // value; the SQL text itself is constant.
        FormattableString sql = $@"
DECLARE @result int;
EXEC @result = sp_getapplock
    @Resource = {ResourceName},
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = {LockTimeoutMilliseconds};
IF @result < 0
    THROW {LockTimeoutErrorNumber}, N'Unable to acquire the authorization mutation lock.', 1;";

        try
        {
            // ExecuteSqlAsync is the parameterized (FormattableString)
            // overload; ExecuteSqlRawAsync only accepts string SQL here.
            await context.Database.ExecuteSqlAsync(
                sql,
                cancellationToken);
        }
        catch (SqlException ex)
            when (ex.Number == LockTimeoutErrorNumber ||
                  ex.Number == DeadlockErrorNumber)
        {
            throw new AuthorizationMutationLockException(
                ex.Number == LockTimeoutErrorNumber
                    ? AuthorizationMutationLockFailure.LockTimeout
                    : AuthorizationMutationLockFailure.Deadlock,
                ex);
        }
    }

    // True when the exception represents a transient authorization
    // serialization failure (lock timeout or deadlock) that may be
    // retried by re-running the whole transaction.
    public static bool IsTransientAuthorizationError(
        Exception exception) =>
        exception is AuthorizationMutationLockException ||
        (exception is SqlException sqlException &&
         sqlException.Number == DeadlockErrorNumber);

    // Bounded backoff for retry attempts (25 ms, 50 ms, 100 ms ...).
    public static int GetRetryDelayMilliseconds(int attempt) =>
        attempt <= 1 ? 25 : 25 * (1 << (attempt - 1));
}

public enum AuthorizationMutationLockFailure
{
    LockTimeout,
    Deadlock,
}

// Raised when the shared lock cannot be acquired within the timeout or
// when SQL Server aborts the transaction as a deadlock victim. Services
// translate an exhausted retry budget into a plain Result.Failure so the
// caller receives the conventional failure contract instead of a 500.
public sealed class AuthorizationMutationLockException : Exception
{
    public AuthorizationMutationLockFailure Failure { get; }

    public AuthorizationMutationLockException(
        AuthorizationMutationLockFailure failure,
        Exception innerException)
        : base(
            failure == AuthorizationMutationLockFailure.LockTimeout
                ? "Unable to acquire the authorization mutation lock within the timeout."
                : "The authorization operation was deadlocked and has been retried.",
            innerException)
    {
        Failure = failure;
    }
}
