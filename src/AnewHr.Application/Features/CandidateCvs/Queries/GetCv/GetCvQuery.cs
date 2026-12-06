using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Queries.GetCv;

/// <summary>A candidate's CV card (spec 0015, Requirement 1): HR Specialists and HR Managers only (Requirement 7).</summary>
public sealed record GetCvQuery(Guid CandidateId) : IRequest<CandidateCvView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(GetCvQuery)} {{ CandidateId = {CandidateId} }}";
}

public sealed class GetCvQueryHandler(CvReading reading) : IRequestHandler<GetCvQuery, CandidateCvView>
{
    public Task<CandidateCvView> Handle(GetCvQuery request, CancellationToken cancellationToken) => reading.ViewAsync(request.CandidateId, cancellationToken);
}
