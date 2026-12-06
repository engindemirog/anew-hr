using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.MatchAssessments.Queries.GetMatchAssessment;

/// <summary>
/// The Criteria match card of an application (spec 0016, Requirement 8; closes B-96): HR, and the Hiring Manager its
/// position names; any other application is not found exactly as an unknown one.
/// </summary>
public sealed record GetMatchAssessmentQuery(Guid ApplicationId) : IRequest<MatchAssessmentView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    public override string ToString() => $"{nameof(GetMatchAssessmentQuery)} {{ ApplicationId = {ApplicationId} }}";
}

public sealed class GetMatchAssessmentQueryHandler(MatchAssessmentReading reading) : IRequestHandler<GetMatchAssessmentQuery, MatchAssessmentView>
{
    public Task<MatchAssessmentView> Handle(GetMatchAssessmentQuery request, CancellationToken cancellationToken) => reading.ViewAsync(request.ApplicationId, cancellationToken);
}
