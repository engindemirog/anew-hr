using AnewHr.Application.Features.Criteria.Commands.AddCriterion;
using AnewHr.Application.Features.Criteria.Commands.EditCriterion;
using AnewHr.Application.Features.Criteria.Commands.MoveCriterion;
using AnewHr.Application.Features.Criteria.Commands.RemoveCriterion;
using AnewHr.Application.Features.Criteria.Suggestions;
using AnewHr.Application.Features.Criteria.Suggestions.Commands.AcceptSuggestion;
using AnewHr.Application.Features.Criteria.Suggestions.Commands.DismissSuggestion;
using AnewHr.Application.Features.Criteria.Suggestions.Commands.SuggestCriteria;
using AnewHr.Application.Features.Criteria.Suggestions.Queries.GetCriteriaSuggestions;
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
/// Positions (spec 0008) and their criteria (spec 0009, under the position): HR Specialists and HR Managers
/// write them up and change them; a Hiring Manager reads the ones naming them. Every rule is in the Application pipeline (roles, row rule).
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

    /// <summary>
    /// Adds a criterion to a draft (spec 0009); <c>version</c> is the position's, as for every criteria change.
    /// Each criteria change answers the position's details with its criteria and new version.
    /// </summary>
    [HttpPost("{id:guid}/criteria")]
    public async Task<ActionResult<PositionDetails>> AddCriterion(Guid id, CriterionRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(
            new AddCriterionCommand(id, request.Text ?? string.Empty, request.Type ?? string.Empty, request.Note ?? string.Empty, request.Version ?? NoVersion),
            cancellationToken));

    [HttpPut("{id:guid}/criteria/{criterionId:guid}")]
    public async Task<ActionResult<PositionDetails>> EditCriterion(Guid id, Guid criterionId, CriterionRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(
            new EditCriterionCommand(id, criterionId, request.Text ?? string.Empty, request.Type ?? string.Empty, request.Note ?? string.Empty, request.Version ?? NoVersion),
            cancellationToken));

    /// <summary>One place <c>up</c> or <c>down</c>.</summary>
    [HttpPost("{id:guid}/criteria/{criterionId:guid}/move")]
    public async Task<ActionResult<PositionDetails>> MoveCriterion(Guid id, Guid criterionId, MoveCriterionRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new MoveCriterionCommand(id, criterionId, request.Direction ?? string.Empty, request.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/criteria/{criterionId:guid}/remove")]
    public async Task<ActionResult<PositionDetails>> RemoveCriterion(Guid id, Guid criterionId, VersionRequest? request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RemoveCriterionCommand(id, criterionId, request?.Version ?? NoVersion), cancellationToken));

    /// <summary>The newest engine answer of a draft's criteria suggestions, or none (spec 0014); HR only.</summary>
    [HttpGet("{id:guid}/criteria-suggestions")]
    public async Task<ActionResult<CriteriaSuggestionsView>> CriteriaSuggestions(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetCriteriaSuggestionsQuery(id), cancellationToken));

    /// <summary>
    /// Asks the engine for suggestions from the stored posting text (spec 0014). An engine with no answer is a 503
    /// <c>engine-unavailable</c> with its <c>reason</c>; leaving the screen aborts the request, which cancels the call.
    /// </summary>
    [HttpPost("{id:guid}/criteria-suggestions")]
    public async Task<ActionResult<CriteriaSuggestionsView>> SuggestCriteria(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new SuggestCriteriaCommand(id), cancellationToken));

    /// <summary>Accepts as suggested, or as edited when text, type and note are sent; answers the details and the suggestions.</summary>
    [HttpPost("{id:guid}/criteria-suggestions/{suggestionId:guid}/accept")]
    public async Task<ActionResult<AcceptedSuggestion>> AcceptSuggestion(Guid id, Guid suggestionId, AcceptSuggestionRequest? request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new AcceptSuggestionCommand(id, suggestionId, request?.Text, request?.Type, request?.Note, request?.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/criteria-suggestions/{suggestionId:guid}/dismiss")]
    public async Task<ActionResult<CriteriaSuggestionsView>> DismissSuggestion(Guid id, Guid suggestionId, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new DismissSuggestionCommand(id, suggestionId), cancellationToken));

    /// <summary>No version given: no row has it, so the change answers "changed meanwhile" (after access is decided).</summary>
    private const uint NoVersion = 0;

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    public sealed record PositionRequest(string? Title, string? Unit, Guid? HiringManagerId, string? PostingText);

    public sealed record EditPositionRequest(string? Title, string? Unit, Guid? HiringManagerId, string? PostingText, uint? Version);

    public sealed record VersionRequest(uint? Version);

    public sealed record CriterionRequest(string? Text, string? Type, string? Note, uint? Version);

    public sealed record MoveCriterionRequest(string? Direction, uint? Version);

    /// <summary>Text, type and note only for "Edit and accept" (spec 0014); the text and note are never printed.</summary>
    public sealed record AcceptSuggestionRequest(string? Text, string? Type, string? Note, uint? Version)
    {
        public override string ToString() => $"{nameof(AcceptSuggestionRequest)} {{ Edited = {Text is not null || Type is not null || Note is not null}, Version = {Version} }}";
    }
}
