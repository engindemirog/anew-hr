using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Queries.GetScorecard;

/// <summary>A submitted scorecard, read-only (spec 0018, Requirement 7): HR, and the Hiring Manager of the application's position.</summary>
public sealed record GetScorecardQuery(Guid ScorecardId) : IRequest<ScorecardView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    public override string ToString() => $"{nameof(GetScorecardQuery)} {{ ScorecardId = {ScorecardId} }}";
}

public sealed class GetScorecardQueryHandler(InterviewKitReading reading) : IRequestHandler<GetScorecardQuery, ScorecardView>
{
    public Task<ScorecardView> Handle(GetScorecardQuery request, CancellationToken cancellationToken) => reading.ScorecardAsync(request.ScorecardId, cancellationToken);
}
