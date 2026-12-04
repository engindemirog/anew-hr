using AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(ISender sender) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<GetSystemStatusResponse>> GetStatus(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetSystemStatusQuery(), cancellationToken));
}
