using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Queries.GetCvOriginal;

/// <summary>The original file of the CV the screen showed (spec 0015, Requirement 5): HR only; not after the retention end.</summary>
public sealed record GetCvOriginalQuery(Guid CandidateId, Guid CvId) : IRequest<CvOriginal>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(GetCvOriginalQuery)} {{ CandidateId = {CandidateId}, CvId = {CvId} }}";
}

public sealed class GetCvOriginalQueryHandler(CvReading reading) : IRequestHandler<GetCvOriginalQuery, CvOriginal>
{
    public Task<CvOriginal> Handle(GetCvOriginalQuery request, CancellationToken cancellationToken) => reading.OriginalAsync(request.CandidateId, request.CvId, cancellationToken);
}
