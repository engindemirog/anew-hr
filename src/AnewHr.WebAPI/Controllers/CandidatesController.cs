using AnewHr.Application.Features.Candidates.Commands.AddApplication;
using AnewHr.Application.Features.Candidates.Commands.RecordCandidate;
using AnewHr.Application.Features.Candidates.Commands.RecordConsent;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Application.Features.Candidates.Queries.ListCandidates;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Candidates and their applications (spec 0010): HR Specialists and HR Managers only. Every rule is in the
/// Application pipeline (roles first, then validation), so a refused caller learns nothing from the body.
/// </summary>
[ApiController]
[Route("api/v1/candidates")]
public sealed class CandidatesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListCandidatesResponse>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListCandidatesQuery(), cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CandidateDetails>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetCandidateQuery(id), cancellationToken));

    /// <summary>Dates are <c>yyyy-MM-dd</c>; consent <c>Given</c> carries its date, <c>NotGiven</c> none.</summary>
    [HttpPost]
    public async Task<ActionResult<RecordedCandidate>> Record(CandidateRequest request, CancellationToken cancellationToken)
    {
        RecordedCandidate recorded = await sender.Send(
            new RecordCandidateCommand(
                request.FullName ?? string.Empty,
                request.Email,
                request.Phone,
                request.Source ?? string.Empty,
                request.ConsentStatus ?? string.Empty,
                request.ConsentDate,
                request.RetentionEndsOn ?? string.Empty),
            cancellationToken);
        return Created($"/api/v1/candidates/{recorded.Id}", recorded);
    }

    /// <summary>A consent change with its date; <c>version</c> is the one the record was loaded with (spec 0010, Requirement 5).</summary>
    [HttpPost("{id:guid}/consent")]
    public async Task<ActionResult<CandidateDetails>> Consent(Guid id, ConsentRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RecordConsentCommand(id, request.Status ?? string.Empty, request.Date, request.Version ?? NoVersion), cancellationToken));

    /// <summary>Adds the candidate to an Open position; answers the record with its applications.</summary>
    [HttpPost("{id:guid}/applications")]
    public async Task<ActionResult<CandidateDetails>> AddApplication(Guid id, ApplicationRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new AddApplicationCommand(id, request.PositionId ?? Guid.Empty), cancellationToken));

    /// <summary>No version given: no row has it, so the change answers "changed meanwhile" (after access is decided).</summary>
    private const uint NoVersion = 0;

    // Every member optional and dates as text: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    /// <summary>Personal data: MVC logs action arguments at Trace, so the text form names no value (spec 0010, AC-9).</summary>
    public sealed record CandidateRequest(string? FullName, string? Email, string? Phone, string? Source, string? ConsentStatus, string? ConsentDate, string? RetentionEndsOn)
    {
        public override string ToString() => nameof(CandidateRequest);
    }

    /// <summary>The consent date is a date the candidate gave: never in a log line (AC-9).</summary>
    public sealed record ConsentRequest(string? Status, string? Date, uint? Version)
    {
        public override string ToString() => $"{nameof(ConsentRequest)} {{ Status = {Status}, Version = {Version} }}";
    }

    public sealed record ApplicationRequest(Guid? PositionId);
}
