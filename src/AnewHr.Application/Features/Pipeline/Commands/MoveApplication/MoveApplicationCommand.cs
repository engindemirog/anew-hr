using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.MoveApplication;

/// <summary>
/// HR moves an application one stage forward or back (spec 0011, Requirement 1, AC-1). Spec 0020: a forward move
/// carries a <see cref="Reason"/> of the target stage's list and takes <see cref="Rationale"/> as its optional note
/// (required with <i>Other</i>); a step back carries no reason and needs the rationale. <see cref="Version"/> is the
/// application's version the screen showed. Answers the application view.
/// </summary>
public sealed record MoveApplicationCommand(Guid ApplicationId, string ToStage, string? Reason, string? Rationale, uint Version) : IRequest<ApplicationView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The rationale or note is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(MoveApplicationCommand)} {{ ApplicationId = {ApplicationId}, ToStage = {ToStage}, Reason = {Reason}, Version = {Version} }}";
}

/// <summary>
/// What needs no stage (plan 0020, amendment A-3): the target stage, a reason that is a move reason when given, and a
/// rationale or note within its bounds when written. Whether a reason or a rationale is required depends on the
/// direction, which the write path finds after the row is locked.
/// </summary>
public sealed class MoveApplicationCommandValidator : AbstractValidator<MoveApplicationCommand>
{
    public const string StageInvalid = "applications.stage-invalid";

    public MoveApplicationCommandValidator()
    {
        RuleFor(c => c.ToStage).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<ApplicationStage>(s, out _)).WithMessage(StageInvalid);
        RuleFor(c => c.Reason)
            .Must(s => CandidateContentRules.IsBlank(s) || CandidateContentRules.TryParse<MoveReason>(s, out _)).WithMessage(DecisionRules.ReasonInvalid);
        DecisionRules.Note(RuleFor(c => c.Rationale));
    }
}

public sealed class MoveApplicationCommandHandler(PipelineDecisions decisions) : IRequestHandler<MoveApplicationCommand, ApplicationView>
{
    public Task<ApplicationView> Handle(MoveApplicationCommand request, CancellationToken cancellationToken)
    {
        ApplicationStage to = CandidateContentRules.Parse<ApplicationStage>(request.ToStage);
        MoveReason? reason = CandidateContentRules.IsBlank(request.Reason) ? null : CandidateContentRules.Parse<MoveReason>(request.Reason!);

        // A passed retention end stops moves: no further processing of the person (spec 0011, Clarify, S3).
        return decisions.DecideAsync(request.ApplicationId, request.Version, request.Rationale, refusedAfterRetentionEnd: true, (application, now) => application.Move(to, reason, now), cancellationToken);
    }
}
