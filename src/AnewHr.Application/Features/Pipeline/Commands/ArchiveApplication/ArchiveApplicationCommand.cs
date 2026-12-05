using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;

/// <summary>
/// HR archives an application in its stage with a reason from the list and a rationale (spec 0011, Requirement 3,
/// AC-3). A passed retention end does not prevent it: HR must be able to close the application out. Nothing is
/// sent to the candidate (BR-06; backlog B-67).
/// </summary>
public sealed record ArchiveApplicationCommand(Guid ApplicationId, string Reason, string Rationale, uint Version) : IRequest<ApplicationView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(ArchiveApplicationCommand)} {{ ApplicationId = {ApplicationId}, Reason = {Reason}, Version = {Version} }}";
}

public sealed class ArchiveApplicationCommandValidator : AbstractValidator<ArchiveApplicationCommand>
{
    public const string ReasonInvalid = "applications.reason-invalid";

    public ArchiveApplicationCommandValidator()
    {
        RuleFor(c => c.Reason).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<ArchiveReason>(s, out _)).WithMessage(ReasonInvalid);
        DecisionRules.Rationale(RuleFor(c => c.Rationale));
    }
}

public sealed class ArchiveApplicationCommandHandler(PipelineDecisions decisions) : IRequestHandler<ArchiveApplicationCommand, ApplicationView>
{
    public Task<ApplicationView> Handle(ArchiveApplicationCommand request, CancellationToken cancellationToken)
    {
        ArchiveReason reason = CandidateContentRules.Parse<ArchiveReason>(request.Reason);
        return decisions.DecideAsync(request.ApplicationId, request.Version, request.Rationale, refusedAfterRetentionEnd: false, (application, now) => application.Archive(reason, now), cancellationToken);
    }
}
