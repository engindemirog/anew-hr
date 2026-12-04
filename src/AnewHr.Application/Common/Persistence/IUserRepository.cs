using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>Users of the current tenant only (tenant filter, A7).</summary>
public interface IUserRepository
{
    void Add(User user);

    Task<User?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken);
}
