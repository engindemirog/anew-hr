using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class SessionRepository(AnewHrDbContext context) : ISessionRepository
{
    public void Add(Session session) => context.Sessions.Add(session);

    public Task<Session?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Sessions.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<int> EndAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        // One statement; the named tenant filter still applies (A7).
        context.Sessions
            .Where(s => s.UserId == userId && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), cancellationToken);
}
