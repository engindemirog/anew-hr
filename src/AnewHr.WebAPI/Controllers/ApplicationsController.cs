using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplication;
using AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;
using AnewHr.Application.Features.Pipeline.Queries.GetApplication;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// An application and the decisions on it (spec 0011): HR and the position's Hiring Manager read it; only HR moves,
/// archives and restores. Every rule is in the Application pipeline (roles first, then validation, then the row
/// rule), so a refused caller learns nothing from the body. Each decision answers the application as it is now.
/// </summary>
[ApiController]
[Route("api/v1/applications")]
public sealed class ApplicationsController(ISender sender) : ControllerBase
{
    /// <summary>No version given: no row has it, so the decision answers "changed meanwhile" (after access is decided).</summary>
    private const uint NoVersion = 0;

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApplicationView>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetApplicationQuery(id), cancellationToken));

    /// <summary>One stage forward (with a reason, spec 0020) or back (with a rationale); <c>version</c> is the one the screen showed.</summary>
    [HttpPost("{id:guid}/moves")]
    public async Task<ActionResult<ApplicationView>> Move(Guid id, MoveRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new MoveApplicationCommand(id, request.ToStage ?? string.Empty, request.Reason, request.Rationale, request.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/archive")]
    public async Task<ActionResult<ApplicationView>> Archive(Guid id, ArchiveRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ArchiveApplicationCommand(id, request.Reason ?? string.Empty, request.Rationale ?? string.Empty, request.Version ?? NoVersion), cancellationToken));

    [HttpPost("{id:guid}/restore")]
    public async Task<ActionResult<ApplicationView>> Restore(Guid id, RestoreRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RestoreApplicationCommand(id, request.Rationale ?? string.Empty, request.Version ?? NoVersion), cancellationToken));

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // A rationale is user content: MVC logs action arguments at Trace, so the text forms leave it out (spec 0011, AC-8).
    // Spec 0020: a forward move's note travels in Rationale (plan 0020, amendment A-3); it is user content too.
    public sealed record MoveRequest(string? ToStage, string? Reason, string? Rationale, uint? Version)
    {
        public override string ToString() => $"{nameof(MoveRequest)} {{ ToStage = {ToStage}, Reason = {Reason}, Version = {Version} }}";
    }

    public sealed record ArchiveRequest(string? Reason, string? Rationale, uint? Version)
    {
        public override string ToString() => $"{nameof(ArchiveRequest)} {{ Reason = {Reason}, Version = {Version} }}";
    }

    public sealed record RestoreRequest(string? Rationale, uint? Version)
    {
        public override string ToString() => $"{nameof(RestoreRequest)} {{ Version = {Version} }}";
    }
}
