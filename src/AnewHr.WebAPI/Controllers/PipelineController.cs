using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplications;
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

    /// <summary>
    /// Spec 0020: HR moves 1 to 50 applications of one stage one step forward at once, all or none. A refused batch
    /// answers 409 <c>applications.bulk-refused</c> with every refused application (business id only when found).
    /// </summary>
    [HttpPost("moves")]
    public async Task<ActionResult<BulkMoveView>> MoveSeveral(Guid id, BulkMoveRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(
            new MoveApplicationsCommand(id, request.FromStage ?? string.Empty, request.Items?.Select(i => new BulkMoveItem(i.ApplicationId ?? Guid.Empty, i.Version ?? 0)).ToList(), request.Reason ?? string.Empty, request.Note),
            cancellationToken));

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // The note is user content: MVC logs action arguments at Trace, so the text form leaves it out (spec 0011, AC-8).
    public sealed record BulkMoveRequest(string? FromStage, IReadOnlyList<BulkMoveRequestItem>? Items, string? Reason, string? Note)
    {
        public override string ToString() => $"{nameof(BulkMoveRequest)} {{ FromStage = {FromStage}, Items = {Items?.Count}, Reason = {Reason} }}";
    }

    public sealed record BulkMoveRequestItem(Guid? ApplicationId, uint? Version);
}
