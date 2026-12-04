using AnewHr.Application.Features.Auth;
using AnewHr.Application.Features.Auth.Commands.ContinueSession;
using AnewHr.Application.Features.Auth.Commands.SignIn;
using AnewHr.Application.Features.Auth.Commands.SignOut;
using AnewHr.Application.Features.Auth.Commands.VerifySecondFactor;
using AnewHr.Application.Features.Auth.Queries.GetCurrentUser;
using AnewHr.Application.Features.Me.Commands.SetMyLanguage;
using AnewHr.Domain.Identity;
using AnewHr.WebAPI.Security;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// The access token goes in the body; the session token only in the HttpOnly cookie. The stage
/// tells the web app whether a second step is still due (spec 0004).
/// </summary>
public sealed record AccessTokenResponse(string AccessToken, DateTimeOffset ExpiresAt, SessionStage Stage);

public sealed record SignInRequest(string Email, string Password)
{
    /// <summary>Never prints the password, should the request ever be logged (review round 1, I-1).</summary>
    public override string ToString() => nameof(SignInRequest);
}

public sealed record MyLanguageRequest(string? Tag);

public sealed record SecondFactorCodeRequest(string? Code, string? RecoveryCode)
{
    /// <summary>Never prints a code, should the request ever be logged (spec 0004, AC-8).</summary>
    public override string ToString() => nameof(SecondFactorCodeRequest);
}

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(ISender sender, TimeProvider timeProvider) : ControllerBase
{
    [HttpPost("sign-in")]
    public async Task<ActionResult<AccessTokenResponse>> SignIn(SignInRequest request, CancellationToken cancellationToken) =>
        Started(await sender.Send(new SignInCommand(request.Email ?? string.Empty, request.Password ?? string.Empty), cancellationToken));

    /// <summary>The code step of a pending sign-in (spec 0004): a one-time code or a recovery code.</summary>
    [HttpPost("second-factor")]
    public async Task<ActionResult<AccessTokenResponse>> VerifySecondFactor(SecondFactorCodeRequest request, CancellationToken cancellationToken) =>
        Started(await sender.Send(new VerifySecondFactorCommand(request.Code, request.RecoveryCode), cancellationToken));

    [HttpPost("session")]
    public async Task<ActionResult<AccessTokenResponse>> ContinueSession(CancellationToken cancellationToken) =>
        Started(await sender.Send(new ContinueSessionCommand(RefreshCookie.Read(Request) ?? string.Empty), cancellationToken));

    [HttpPost("sign-out")]
    public async Task<IActionResult> SignOut(CancellationToken cancellationToken)
    {
        await sender.Send(new SignOutCommand(), cancellationToken);
        RefreshCookie.Clear(Response);
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<GetCurrentUserResponse>> Me(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetCurrentUserQuery(), cancellationToken));

    /// <summary>The signed-in person's own language, which follows them to any browser (spec 0006, AC-7).</summary>
    [HttpPut("me/language")]
    public async Task<IActionResult> SetMyLanguage(MyLanguageRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new SetMyLanguageCommand(request.Tag ?? string.Empty), cancellationToken);
        return NoContent();
    }

    private OkObjectResult Started(SessionStartedResponse started)
    {
        // A pending sign-in has no session token yet: no cookie until the second step (spec 0004).
        if (started.SessionToken is not null)
        {
            RefreshCookie.Write(Response, started.SessionToken, timeProvider.GetUtcNow());
        }

        return Ok(new AccessTokenResponse(started.AccessToken.Token, started.AccessToken.ExpiresAt, started.Stage));
    }
}
