using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateSummaries.Queries.GetCandidateSummary;

/// <summary>
/// The Candidate summary of an application (spec 0019, Requirement 7): HR on every position, the Hiring Manager on the
/// positions naming them. Administrators and Employees are refused before any lookup; any other application is not found
/// exactly as an unknown one.
/// </summary>
public sealed record GetCandidateSummaryQuery(Guid ApplicationId) : IRequest<CandidateSummaryView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    public override string ToString() => $"{nameof(GetCandidateSummaryQuery)} {{ ApplicationId = {ApplicationId} }}";
}

public sealed class GetCandidateSummaryQueryHandler(CandidateSummaryReading reading) : IRequestHandler<GetCandidateSummaryQuery, CandidateSummaryView>
{
    public Task<CandidateSummaryView> Handle(GetCandidateSummaryQuery request, CancellationToken cancellationToken) => reading.ReadAsync(request.ApplicationId, cancellationToken);
}
