using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.MoveApplication;

/// <summary>
/// HR moves an application one stage forward or back with a rationale (spec 0011, Requirement 1, AC-1).
/// <see cref="Version"/> is the application's version the screen showed. Answers the application view.
/// </summary>
public sealed record MoveApplicationCommand(Guid ApplicationId, string ToStage, string Rationale, uint Version) : IRequest<ApplicationView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(MoveApplicationCommand)} {{ ApplicationId = {ApplicationId}, ToStage = {ToStage}, Version = {Version} }}";
}

public sealed class MoveApplicationCommandValidator : AbstractValidator<MoveApplicationCommand>
{
    public const string StageInvalid = "applications.stage-invalid";

    public MoveApplicationCommandValidator()
    {
        RuleFor(c => c.ToStage).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<ApplicationStage>(s, out _)).WithMessage(StageInvalid);
        DecisionRules.Rationale(RuleFor(c => c.Rationale));
    }
}

public sealed class MoveApplicationCommandHandler(PipelineDecisions decisions) : IRequestHandler<MoveApplicationCommand, ApplicationView>
{
    public Task<ApplicationView> Handle(MoveApplicationCommand request, CancellationToken cancellationToken)
    {
        ApplicationStage to = CandidateContentRules.Parse<ApplicationStage>(request.ToStage);

        // A passed retention end stops moves: no further processing of the person (spec 0011, Clarify, S3).
        return decisions.DecideAsync(request.ApplicationId, request.Version, request.Rationale, refusedAfterRetentionEnd: true, (application, now) => application.Move(to, now), cancellationToken);
    }
}
