using AnewHr.Application.Features.Applications.Queries.ListPositionApplications;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// A position's applications, masked for every role (spec 0010, Requirement 7). Its own controller, so the
/// positions controller is not touched; the row rule of spec 0008 applies in the Application pipeline.
/// </summary>
[ApiController]
[Route("api/v1/positions/{id:guid}/applications")]
public sealed class PositionApplicationsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PositionApplicationsResponse>> List(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListPositionApplicationsQuery(id), cancellationToken));
}
