using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.MatchAssessments.Commands.AssessApplication;
using AnewHr.Application.Features.MatchAssessments.Commands.RecordHumanVerdict;
using AnewHr.Application.Features.MatchAssessments.Queries.CompareApplications;
using AnewHr.Application.Features.MatchAssessments.Queries.GetMatchAssessment;
using AnewHr.Domain.CandidateEngine;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// The candidate–criteria match matrix of an application (spec 0016). HR and the position's Hiring Manager read it; only
/// HR asks the engine and records a human verdict. Every rule is in the Application pipeline (roles first, then
/// validation, then the row rule), so a refused caller learns nothing from the body. Every answer holds quoted CV words,
/// so none is stored by a browser or a proxy (<c>no-store</c>).
/// </summary>
[ApiController]
public sealed class MatchAssessmentsController(ISender sender) : ControllerBase
{
    [HttpGet("api/v1/applications/{id:guid}/match-assessment")]
    public async Task<ActionResult<MatchAssessmentView>> Get(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetMatchAssessmentQuery(id), cancellationToken));
    }

    /// <summary>
    /// Two to four applications of the position side by side (spec 0017): a pure read of each one's newest assessment. The
    /// ids are bound as text, so a malformed one never becomes a framework 400 ahead of the role check: a value that is not
    /// a GUID names no application and is answered as an unknown one ("not found") after the role check and validation.
    /// </summary>
    [HttpGet("api/v1/positions/{id:guid}/comparison")]
    public async Task<ActionResult<ComparisonView>> Compare(Guid id, [FromQuery(Name = "applications")] string[]? applications, CancellationToken cancellationToken)
    {
        NoStore();
        Guid[] ids = [.. (applications ?? []).Select(value => Guid.TryParse(value, out Guid parsed) ? parsed : Guid.NewGuid())];
        return Ok(await sender.Send(new CompareApplicationsQuery(id, ids), cancellationToken));
    }

    /// <summary>
    /// Asks the engine to assess the application's current CV against the position's criteria. An engine with no answer is
    /// a 503 <c>engine-unavailable</c> with its <c>reason</c>; nothing is stored then and the earlier assessment stays.
    /// </summary>
    [HttpPost("api/v1/applications/{id:guid}/match-assessments")]
    public async Task<ActionResult<MatchAssessmentView>> Assess(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new AssessApplicationCommand(id), cancellationToken));
    }

    [HttpPost("api/v1/match-assessments/{id:guid}/criteria/{criterionId:guid}/human-verdicts")]
    public async Task<ActionResult<MatchAssessmentView>> RecordHumanVerdict(Guid id, Guid criterionId, HumanVerdictRequest? request, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new RecordHumanVerdictCommand(id, criterionId, VerdictOf(request?.Verdict), request?.Note), cancellationToken));
    }

    /// <summary>Only the three names; anything else is no verdict, which validation answers after access is decided.</summary>
    private static MatchVerdict? VerdictOf(string? verdict) => verdict switch
    {
        nameof(MatchVerdict.Met) => MatchVerdict.Met,
        nameof(MatchVerdict.NotMet) => MatchVerdict.NotMet,
        nameof(MatchVerdict.Uncertain) => MatchVerdict.Uncertain,
        _ => null,
    };

    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // A note is user content: MVC logs action arguments at Trace, so the text form leaves it out.
    public sealed record HumanVerdictRequest(string? Verdict, string? Note)
    {
        public override string ToString() => $"{nameof(HumanVerdictRequest)} {{ Verdict = {Verdict} }}";
    }
}
