using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Finds a login or a session before any tenant is known: the only cross-tenant lookups, used by
/// sign-in and continuing a session. Implemented in Persistence <c>Tenancy</c> (A7).
/// </summary>
public interface ISignInDirectory
{
    Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<User?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// The user as stored now, read under a shared row lock held until the transaction ends: a sign-in
    /// that stores its session in the same transaction serializes with a deactivation or role change,
    /// which lock the row for update (spec 0005, review round 1, H-1). Refused outside a transaction.
    /// </summary>
    Task<User?> ReadUserForSessionAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether the user has switched the second factor on (spec 0004): sign-in decides its next step by it.</summary>
    Task<bool> HasEnabledSecondFactorAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The session whose current or previous token has this hash.</summary>
    Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the session token only if <paramref name="presentedHash"/> is still the current one
    /// and the session has not ended — one atomic update, so a token is exchanged at most once
    /// (review round 1, M-1). False when another exchange got there first.
    /// </summary>
    Task<bool> RotateSessionAsync(Guid sessionId, string presentedHash, string newHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ends the session if it has not ended yet.</summary>
    Task EndSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);
}
