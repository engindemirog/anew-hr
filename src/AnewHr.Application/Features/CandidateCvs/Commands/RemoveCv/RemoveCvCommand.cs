using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Commands.RemoveCv;

/// <summary>
/// HR removes the CV the screen showed after confirming (spec 0015, Requirement 6, AC-6): the original and the masked
/// text are deleted; also after the retention end. A CV changed meanwhile is refused. Answers the card.
/// </summary>
public sealed record RemoveCvCommand(Guid CandidateId, Guid CvId) : IRequest<CandidateCvView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(RemoveCvCommand)} {{ CandidateId = {CandidateId}, CvId = {CvId} }}";
}

public sealed class RemoveCvCommandHandler(CvAttachment attachment, CvReading reading) : IRequestHandler<RemoveCvCommand, CandidateCvView>
{
    public async Task<CandidateCvView> Handle(RemoveCvCommand request, CancellationToken cancellationToken)
    {
        await attachment.RemoveAsync(request.CandidateId, request.CvId, cancellationToken);
        return await reading.ViewAsync(request.CandidateId, CancellationToken.None);
    }
}
