using AnewHr.Application.Features.SecondFactors.Commands.ConfirmEnrolment;
using AnewHr.Application.Features.SecondFactors.Commands.DisableSecondFactor;
using AnewHr.Application.Features.SecondFactors.Commands.StartEnrolment;
using AnewHr.Application.Features.SecondFactors.Queries.GetSecondFactorStatus;
using AnewHr.Domain.Identity;
using AnewHr.WebAPI.Security;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

public sealed record CodeRequest(string? Code)
{
    /// <summary>Never prints the code (spec 0004, AC-8).</summary>
    public override string ToString() => nameof(CodeRequest);
}

/// <summary>
/// The recovery codes, this once. When the enrolment completed a pending sign-in, the access token
/// comes too, and the session token in the HttpOnly cookie.
/// </summary>
public sealed record EnrolmentConfirmedResponse(IReadOnlyList<string> RecoveryCodes, string? AccessToken, DateTimeOffset? ExpiresAt, SessionStage? Stage)
{
    public override string ToString() => nameof(EnrolmentConfirmedResponse);
}

/// <summary>My security and enrolment (spec 0004). Access is decided in the Application pipeline.</summary>
[ApiController]
[Route("api/v1/second-factor")]
public sealed class SecondFactorController(ISender sender, TimeProvider timeProvider) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<GetSecondFactorStatusResponse>> Status(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetSecondFactorStatusQuery(), cancellationToken));

    [HttpPost("enrolment")]
    public async Task<ActionResult<StartEnrolmentResponse>> StartEnrolment(CancellationToken cancellationToken)
    {
        // The secret must not linger in any cache (spec 0004, AC-8).
        Response.Headers.CacheControl = "no-store";
        return Ok(await sender.Send(new StartEnrolmentCommand(), cancellationToken));
    }

    [HttpPost("enrolment/confirm")]
    public async Task<ActionResult<EnrolmentConfirmedResponse>> ConfirmEnrolment(CodeRequest request, CancellationToken cancellationToken)
    {
        ConfirmEnrolmentResponse confirmed = await sender.Send(new ConfirmEnrolmentCommand(request.Code ?? string.Empty), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        if (confirmed.Started is { SessionToken: { } sessionToken } started)
        {
            RefreshCookie.Write(Response, sessionToken, timeProvider.GetUtcNow());
            return Ok(new EnrolmentConfirmedResponse(confirmed.RecoveryCodes, started.AccessToken.Token, started.AccessToken.ExpiresAt, started.Stage));
        }

        return Ok(new EnrolmentConfirmedResponse(confirmed.RecoveryCodes, null, null, null));
    }

    [HttpPost("disable")]
    public async Task<IActionResult> Disable(CodeRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new DisableSecondFactorCommand(request.Code ?? string.Empty), cancellationToken);
        return NoContent();
    }
}
