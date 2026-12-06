using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Queries.GetCvEvidenceText;

/// <summary>The masked evidence text of the CV the screen showed (spec 0015, Requirement 5): HR only; not after the retention end.</summary>
public sealed record GetCvEvidenceTextQuery(Guid CandidateId, Guid CvId) : IRequest<CvEvidenceTextView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(GetCvEvidenceTextQuery)} {{ CandidateId = {CandidateId}, CvId = {CvId} }}";
}

public sealed class GetCvEvidenceTextQueryHandler(CvReading reading) : IRequestHandler<GetCvEvidenceTextQuery, CvEvidenceTextView>
{
    public Task<CvEvidenceTextView> Handle(GetCvEvidenceTextQuery request, CancellationToken cancellationToken) => reading.EvidenceTextAsync(request.CandidateId, request.CvId, cancellationToken);
}
