namespace AnewHr.Application.Common.Persistence;

public interface IUnitOfWork
{
    /// <summary>Saves all changes atomically; a uniqueness collision becomes a <c>ConflictException</c>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction: its conditional updates, locks and the
    /// saved changes commit together or not at all (spec 0005). The work calls <see cref="SaveChangesAsync"/> itself.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
