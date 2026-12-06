using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.MatchAssessments.Commands.AssessApplication;

/// <summary>
/// HR asks the engine to assess one application against its position's criteria (spec 0016, Requirements 1–5). It carries
/// the application's id only: the engine reads the stored masked CV text and criteria, nothing the request could add.
/// Answers the card with the new assessment.
/// </summary>
public sealed record AssessApplicationCommand(Guid ApplicationId) : IRequest<MatchAssessmentView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(AssessApplicationCommand)} {{ ApplicationId = {ApplicationId} }}";
}

public sealed class AssessApplicationCommandHandler(MatchAssessmentRun run, MatchAssessmentReading reading)
    : IRequestHandler<AssessApplicationCommand, MatchAssessmentView>
{
    public async Task<MatchAssessmentView> Handle(AssessApplicationCommand request, CancellationToken cancellationToken)
    {
        await run.AssessAsync(request.ApplicationId, cancellationToken);

        // Stored even if the person left meanwhile; the answer is read without their token.
        return await reading.ViewAsync(request.ApplicationId, CancellationToken.None);
    }
}
