namespace AnewHr.Application.Common.Persistence;

public interface IUnitOfWork
{
    /// <summary>
    /// Saves all changes atomically; a uniqueness collision, or a row changed since it was loaded (its
    /// concurrency token), becomes a <c>ConflictException</c> with <c>ConflictException.Concurrent</c>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction: its conditional updates, locks and the
    /// saved changes commit together or not at all (spec 0005). The work calls <see cref="SaveChangesAsync"/> itself.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>A database transaction is open on this unit of work (spec 0014, B-85: the engine gateway refuses it).</summary>
    bool HasOpenTransaction { get; }

    /// <summary>Something added, changed or removed is not saved yet (spec 0014, B-85: the engine gateway refuses it).</summary>
    bool HasPendingChanges { get; }
}
