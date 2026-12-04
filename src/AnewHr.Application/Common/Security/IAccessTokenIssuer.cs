using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Security;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Issues the short-lived access token of a session.</summary>
public interface IAccessTokenIssuer
{
    /// <summary>How long an access token lives; the session continues past it (spec 0002, AC-6).</summary>
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    AccessToken Issue(User user, Guid sessionId);
}
