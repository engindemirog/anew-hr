using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.Auth;

/// <summary>
/// A started or continued session: the short-lived access token for the body and the single-use
/// session token for the HttpOnly cookie. The WebAPI never returns the session token in the body.
/// A pending sign-in (spec 0004) has no session token yet: its <see cref="Stage"/> names the step
/// still due, and its access token reaches only that step.
/// </summary>
public sealed record SessionStartedResponse(AccessToken AccessToken, string? SessionToken, SessionStage Stage = SessionStage.Complete)
{
    public override string ToString() => $"{nameof(SessionStartedResponse)} {{ ExpiresAt = {AccessToken.ExpiresAt:O} }}";
}
