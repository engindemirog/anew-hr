using AnewHr.Application.Common.Security;

namespace AnewHr.Application.Features.Auth;

/// <summary>
/// A started or continued session: the short-lived access token for the body and the single-use
/// session token for the HttpOnly cookie. The WebAPI never returns the session token in the body.
/// </summary>
public sealed record SessionStartedResponse(AccessToken AccessToken, string SessionToken)
{
    public override string ToString() => $"{nameof(SessionStartedResponse)} {{ ExpiresAt = {AccessToken.ExpiresAt:O} }}";
}
