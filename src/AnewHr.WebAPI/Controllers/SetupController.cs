using AnewHr.Application.Features.Setup.Commands.RunSetup;
using AnewHr.Application.Features.Setup.Queries.GetSetupState;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

[ApiController]
[Route("api/v1/setup")]
public sealed class SetupController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<GetSetupStateResponse>> GetState(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetSetupStateQuery(), cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Run(RunSetupCommand command, CancellationToken cancellationToken)
    {
        await sender.Send(command, cancellationToken);
        return NoContent();
    }
}
