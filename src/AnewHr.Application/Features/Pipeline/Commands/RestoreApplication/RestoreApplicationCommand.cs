using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;

/// <summary>
/// HR restores an archived application with a rationale to the stage it was archived from (spec 0011,
/// Requirement 4, AC-4). Refused once the candidate's retention end has passed.
/// </summary>
public sealed record RestoreApplicationCommand(Guid ApplicationId, string Rationale, uint Version) : IRequest<ApplicationView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(RestoreApplicationCommand)} {{ ApplicationId = {ApplicationId}, Version = {Version} }}";
}

public sealed class RestoreApplicationCommandValidator : AbstractValidator<RestoreApplicationCommand>
{
    public RestoreApplicationCommandValidator() =>
        DecisionRules.Rationale(RuleFor(c => c.Rationale));
}

public sealed class RestoreApplicationCommandHandler(PipelineDecisions decisions) : IRequestHandler<RestoreApplicationCommand, ApplicationView>
{
    public Task<ApplicationView> Handle(RestoreApplicationCommand request, CancellationToken cancellationToken) =>
        decisions.DecideAsync(request.ApplicationId, request.Version, request.Rationale, refusedAfterRetentionEnd: true, (application, now) => application.Restore(now), cancellationToken);
}
