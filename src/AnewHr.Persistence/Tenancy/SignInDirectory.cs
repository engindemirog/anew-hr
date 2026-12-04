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

    public Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        // Rationale (A7): the session token identifies the tenant; both token hashes are unique.
        context.Sessions.IgnoreQueryFilters().SingleOrDefaultAsync(
            s => s.CurrentTokenHash == tokenHash || s.PreviousTokenHash == tokenHash, cancellationToken);
}
