namespace AnewHr.Application.Common.Persistence;

public interface IUnitOfWork
{
    /// <summary>Saves all changes atomically; a uniqueness collision becomes a <c>ConflictException</c>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
