using MicroERP.Application.Common.Interfaces;
using MicroERP.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace MicroERP.SpecialLeaveTests;

/// <summary>
/// Thread-safe counters for the service's transaction usage: how many
/// transactions were begun, committed and rolled back (an implicit rollback
/// on dispose without commit counts as a rollback, mirroring SQL semantics).
/// </summary>
internal sealed class TransactionCounter
{
    private int _begun;
    private int _committed;
    private int _rolledBack;

    public int Begun => Volatile.Read(ref _begun);

    public int Committed => Volatile.Read(ref _committed);

    public int RolledBack => Volatile.Read(ref _rolledBack);

    internal void RecordBegin() => Interlocked.Increment(ref _begun);

    internal void RecordCommit() => Interlocked.Increment(ref _committed);

    internal void RecordRollback() => Interlocked.Increment(ref _rolledBack);
}

/// <summary>
/// DatabaseFacade decorator that counts BeginTransactionAsync calls and
/// wraps the returned transaction so Commit/Rollback/Dispose are counted.
/// </summary>
internal sealed class CountingDatabaseFacade : DatabaseFacade
{
    private readonly TransactionCounter _counter;

    public CountingDatabaseFacade(DbContext context, TransactionCounter counter)
        : base(context)
    {
        _counter = counter;
    }

    public override Task<IDbContextTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default)
    {
        return BeginAndCountAsync(cancellationToken);
    }

    private async Task<IDbContextTransaction> BeginAndCountAsync(
        CancellationToken cancellationToken)
    {
        var transaction = await base.BeginTransactionAsync(cancellationToken);
        _counter.RecordBegin();
        return new CountingTransaction(transaction, _counter);
    }
}

/// <summary>
/// IDbContextTransaction decorator that records commit/rollback. Disposing
/// without a prior commit or rollback is counted as a rollback (implicit
/// rollback on dispose, the SQL Server behavior the production provider
/// exhibits).
/// </summary>
internal sealed class CountingTransaction : IDbContextTransaction
{
    private readonly IDbContextTransaction _inner;
    private readonly TransactionCounter _counter;
    private bool _completed;

    public CountingTransaction(
        IDbContextTransaction inner,
        TransactionCounter counter)
    {
        _inner = inner;
        _counter = counter;
    }

    public Guid TransactionId => _inner.TransactionId;

    public void Commit()
    {
        _inner.Commit();
        _completed = true;
        _counter.RecordCommit();
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        await _inner.CommitAsync(cancellationToken);
        _completed = true;
        _counter.RecordCommit();
    }

    public void Rollback()
    {
        _inner.Rollback();
        _completed = true;
        _counter.RecordRollback();
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        await _inner.RollbackAsync(cancellationToken);
        _completed = true;
        _counter.RecordRollback();
    }

    public void Dispose()
    {
        RecordImplicitRollbackIfNeeded();
        _inner.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        RecordImplicitRollbackIfNeeded();
        await _inner.DisposeAsync();
    }

    private void RecordImplicitRollbackIfNeeded()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _counter.RecordRollback();
    }
}

/// <summary>
/// ApplicationDbContext whose IApplicationDbContext.Database is replaced by
/// the counting facade, so the service's BeginTransactionAsync goes through
/// the counter while every other member behaves exactly as the base context.
/// The class-typed Database property still resolves to the base facade
/// (used by harness EnsureCreated, which must not be counted).
/// </summary>
internal sealed class CountingApplicationDbContext : ApplicationDbContext, IApplicationDbContext
{
    private CountingDatabaseFacade? _countingDatabase;

    public CountingApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public TransactionCounter Counter { get; } = new();

    DatabaseFacade IApplicationDbContext.Database =>
        _countingDatabase ??= new CountingDatabaseFacade(this, Counter);
}
