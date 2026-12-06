using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.InterviewKits.Commands.AcceptQuestion;
using AnewHr.Application.Features.InterviewKits.Commands.AddKitQuestion;
using AnewHr.Application.Features.InterviewKits.Commands.DismissQuestion;
using AnewHr.Application.Features.InterviewKits.Commands.RemoveKitQuestion;
using AnewHr.Application.Features.InterviewKits.Commands.SubmitScorecard;
using AnewHr.Application.Features.InterviewKits.Commands.SuggestQuestions;
using AnewHr.Application.Features.InterviewKits.Queries.GetInterviewKit;
using AnewHr.Application.Features.InterviewKits.Queries.GetScorecard;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// The interview kit and scorecards of an application (spec 0018). HR and the position's Hiring Manager read them and
/// record their own scorecards; only HR asks the engine, decides suggestions and changes the kit. Every rule is in the
/// Application pipeline (roles first, then validation, then the row rule), so a refused caller learns nothing from the
/// body. Every answer holds questions and notes about a candidate, so none is stored by a browser or a proxy
/// (<c>no-store</c>).
/// </summary>
[ApiController]
public sealed class InterviewKitsController(ISender sender) : ControllerBase
{
    [HttpGet("api/v1/applications/{id:guid}/interview-kit")]
    public async Task<ActionResult<InterviewKitView>> Get(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetInterviewKitQuery(id), cancellationToken));
    }

    /// <summary>
    /// Asks the engine for questions for the application's <i>Uncertain</i> criteria. An engine with no answer is a 503
    /// <c>engine-unavailable</c> with its <c>reason</c>; nothing is stored then and the earlier list stays.
    /// </summary>
    [HttpPost("api/v1/applications/{id:guid}/interview-question-runs")]
    public async Task<ActionResult<InterviewKitView>> Suggest(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new SuggestQuestionsCommand(id), cancellationToken));
    }

    [HttpPost("api/v1/interview-question-suggestions/{id:guid}/accept")]
    public async Task<ActionResult<InterviewKitView>> Accept(Guid id, KitQuestionRequest? request, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new AcceptQuestionCommand(id, request?.Question, request?.ListenFor), cancellationToken));
    }

    [HttpPost("api/v1/interview-question-suggestions/{id:guid}/dismiss")]
    public async Task<ActionResult<InterviewKitView>> Dismiss(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new DismissQuestionCommand(id), cancellationToken));
    }

    [HttpPost("api/v1/applications/{id:guid}/interview-kit/questions")]
    public async Task<ActionResult<InterviewKitView>> Add(Guid id, KitQuestionRequest? request, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new AddKitQuestionCommand(id, request?.CriterionId, request?.Question, request?.ListenFor), cancellationToken));
    }

    [HttpPost("api/v1/interview-kit/questions/{id:guid}/removal")]
    public async Task<ActionResult<InterviewKitView>> Remove(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new RemoveKitQuestionCommand(id), cancellationToken));
    }

    [HttpPost("api/v1/applications/{id:guid}/scorecards")]
    public async Task<ActionResult<InterviewKitView>> Submit(Guid id, ScorecardRequest? request, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(
            new SubmitScorecardCommand(id, request?.InterviewDate, request?.Replaces, request?.Findings?.Select(f => new ScorecardFindingInput(f?.CriterionId, f?.Finding, f?.Note)).ToList()),
            cancellationToken));
    }

    [HttpGet("api/v1/scorecards/{id:guid}")]
    public async Task<ActionResult<ScorecardView>> GetScorecard(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetScorecardQuery(id), cancellationToken));
    }

    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // The texts are content about a candidate: MVC logs action arguments at Trace, so the text forms leave them out.
    public sealed record KitQuestionRequest(Guid? CriterionId, string? Question, string? ListenFor)
    {
        public override string ToString() => $"{nameof(KitQuestionRequest)} {{ CriterionId = {CriterionId} }}";
    }

    public sealed record ScorecardRequest(string? InterviewDate, Guid? Replaces, IReadOnlyList<ScorecardFindingRequest?>? Findings)
    {
        public override string ToString() => $"{nameof(ScorecardRequest)} {{ Findings = {Findings?.Count ?? 0} }}";
    }

    public sealed record ScorecardFindingRequest(Guid? CriterionId, string? Finding, string? Note)
    {
        public override string ToString() => $"{nameof(ScorecardFindingRequest)} {{ CriterionId = {CriterionId}, Finding = {Finding} }}";
    }
}
