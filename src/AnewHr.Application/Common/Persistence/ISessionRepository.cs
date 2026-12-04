using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

public interface ISessionRepository
{
    void Add(Session session);

    /// <summary>A session of the current tenant (tenant filter, A7).</summary>
    Task<Session?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Ends every session of the user that has not ended yet, in one statement (spec 0005, AC-6, AC-7).
    /// The session-live check of every secured request then refuses them with "session ended".
    /// </summary>
    Task<int> EndAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
