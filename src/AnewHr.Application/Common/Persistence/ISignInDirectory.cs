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

    /// <summary>The session whose current or previous token has this hash.</summary>
    Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
}
