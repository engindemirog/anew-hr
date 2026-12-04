using AnewHr.Application.Features.SetupLinks.Commands.SetPassword;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// The invited person's own password through their setup link, without being signed in (spec 0005,
/// Requirement 3). The link's secret travels in the body, never in the URL, so no access log holds it.
/// </summary>
public sealed record SetPasswordRequest(string? Token, string? Password, string? RepeatPassword)
{
    /// <summary>Neither the link nor the password prints (spec 0005, AC-11).</summary>
    public override string ToString() => nameof(SetPasswordRequest);
}

[ApiController]
[Route("api/v1/setup-links")]
public sealed class SetupLinksController(ISender sender) : ControllerBase
{
    [HttpPost("password")]
    public async Task<IActionResult> SetPassword(SetPasswordRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new SetPasswordCommand(request.Token ?? string.Empty, request.Password ?? string.Empty, request.RepeatPassword ?? string.Empty), cancellationToken);
        return NoContent();
    }
}
