using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Queries.GetPositionPipeline;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// A position's pipeline, masked for every role (spec 0011, Requirement 6). Its own controller, so the positions
/// and position-applications controllers are not touched; the row rule of spec 0008 applies in the Application pipeline.
/// </summary>
[ApiController]
[Route("api/v1/positions/{id:guid}/pipeline")]
public sealed class PipelineController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PositionPipelineView>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetPositionPipelineQuery(id), cancellationToken));
}
