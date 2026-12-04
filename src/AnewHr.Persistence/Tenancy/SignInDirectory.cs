using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Tenancy;

/// <summary>
/// The only place that bypasses the tenant filter (A7). Sign-in and continuing a session start
/// before any tenant is known: the e-mail address or the session token is what identifies the
/// tenant. Each lookup is by a unique key and returns one login or session, never a list.
/// </summary>
internal sealed class SignInDirectory(AnewHrDbContext context) : ISignInDirectory
{
    public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        // Rationale (A7): the tenant is not known yet; the e-mail is unique across the installation.
        context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public Task<User?> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        // Rationale (A7): the session's own user, found through a session that was itself found by its token.
        context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public Task<User?> ReadUserForSessionAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The user is read for a session only inside a transaction.");
        }

        // Rationale (A7): the user the e-mail and password just identified. Not tracked: the values
        // must be the stored ones, not those read before the password check.
        return context.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {userId} FOR SHARE")
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> HasEnabledSecondFactorAsync(Guid userId, CancellationToken cancellationToken) =>
        // Rationale (A7): the user the e-mail and password just identified; the tenant is not known yet.
        context.SecondFactors.IgnoreQueryFilters().AnyAsync(f => f.UserId == userId && f.EnabledAt != null, cancellationToken);

    public Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        // Rationale (A7): the session token identifies the tenant; both token hashes are unique.
        context.Sessions.IgnoreQueryFilters().SingleOrDefaultAsync(
            s => s.CurrentTokenHash == tokenHash || s.PreviousTokenHash == tokenHash, cancellationToken);

    public async Task<bool> RotateSessionAsync(Guid sessionId, string presentedHash, string newHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        // Rationale (A7): the same session the presented token identified; the condition on the
        // current hash makes the exchange single-use under parallel requests (M-1).
        await context.Sessions.IgnoreQueryFilters()
            .Where(s => s.Id == sessionId && s.CurrentTokenHash == presentedHash && s.EndedAt == null)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.PreviousTokenHash, presentedHash)
                    .SetProperty(s => s.CurrentTokenHash, newHash)
                    .SetProperty(s => s.LastUsedAt, now),
                cancellationToken) == 1;

    public async Task EndSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        // Rationale (A7): the same session the presented token identified.
        await context.Sessions.IgnoreQueryFilters()
            .Where(s => s.Id == sessionId && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), cancellationToken);
}
