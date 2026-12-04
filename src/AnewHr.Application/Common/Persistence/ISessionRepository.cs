using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

public interface ISessionRepository
{
    void Add(Session session);

    /// <summary>A session of the current tenant (tenant filter, A7).</summary>
    Task<Session?> FindAsync(Guid id, CancellationToken cancellationToken);
}
