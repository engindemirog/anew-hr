using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Finds and uses a setup link before any tenant is known: the person setting their password is not
/// signed in, so the link's token is what identifies the tenant. Implemented in Persistence
/// <c>Tenancy</c>, the only place allowed to bypass the tenant filter (A7).
/// </summary>
public interface ISetupLinkDirectory
{
    /// <summary>
    /// Uses the link with this token hash if it is unused, not replaced, issued less than 72 hours
    /// before <paramref name="now"/>, and its user is still invited — one conditional update, so a
    /// link is used at most once. Returns the used link, or none when any condition failed.
    /// </summary>
    Task<SetupLink?> TryUseAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The link's own user.</summary>
    Task<User?> FindUserAsync(Guid userId, CancellationToken cancellationToken);
}
