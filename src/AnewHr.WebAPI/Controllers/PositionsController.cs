using AnewHr.Application.Features.Positions.Commands.ClosePosition;
using AnewHr.Application.Features.Positions.Commands.CreatePosition;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Application.Features.Positions.Commands.OpenPosition;
using AnewHr.Application.Features.Positions.Commands.ReopenPosition;
using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Application.Features.Positions.Queries.ListHiringManagers;
using AnewHr.Application.Features.Positions.Queries.ListPositions;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Positions (spec 0008): HR Specialists and HR Managers write them up and change their status; a Hiring
/// Manager reads the ones naming them. Every rule is in the Application pipeline (roles, row rule).
/// </summary>
[ApiController]
[Route("api/v1/positions")]
public sealed class PositionsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListPositionsResponse>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListPositionsQuery(), cancellationToken));

    /// <summary>The form's hiring-manager picker: active Hiring Managers, names only.</summary>
    [HttpGet("hiring-managers")]
    public async Task<ActionResult<ListHiringManagersResponse>> HiringManagers(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListHiringManagersQuery(), cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PositionDetails>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetPositionQuery(id), cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CreatedPosition>> Create(PositionRequest request, CancellationToken cancellationToken)
    {
        CreatedPosition created = await sender.Send(
            new CreatePositionCommand(request.Title ?? string.Empty, request.Unit ?? string.Empty, request.HiringManagerId, request.PostingText ?? string.Empty),
            cancellationToken);
        return Created($"/api/v1/positions/{created.Id}", created);
    }

    /// <summary>Edits a draft; <c>version</c> is the one the form was loaded with (spec 0008, Requirement 7).</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<PositionChanged>> Edit(Guid id, EditPositionRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(
            new EditPositionCommand(id, request.Title ?? string.Empty, request.Unit ?? string.Empty, request.HiringManagerId, request.PostingText ?? string.Empty, request.Version ?? NoVersion),
            cancellationToken));

    [HttpPost("{id:guid}/open")]
    public async Task<ActionResult<PositionChanged>> Open(Guid id, VersionRequest? request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new OpenPositionCommand(id, request?.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/close")]
    public async Task<ActionResult<PositionChanged>> Close(Guid id, VersionRequest? request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ClosePositionCommand(id, request?.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/reopen")]
    public async Task<ActionResult<PositionChanged>> Reopen(Guid id, VersionRequest? request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ReopenPositionCommand(id, request?.Version ?? NoVersion), cancellationToken));

    /// <summary>No version given: no row has it, so the change answers "changed meanwhile" (after access is decided).</summary>
    private const uint NoVersion = 0;

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    public sealed record PositionRequest(string? Title, string? Unit, Guid? HiringManagerId, string? PostingText);

    public sealed record EditPositionRequest(string? Title, string? Unit, Guid? HiringManagerId, string? PostingText, uint? Version);

    public sealed record VersionRequest(uint? Version);
}
