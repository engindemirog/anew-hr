using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Commands.ReplaceCv;

/// <summary>
/// HR replaces the CV the screen showed (<see cref="CvId"/>) with a new file (spec 0015, Requirement 6, AC-6): the old
/// original and its masked text are deleted in the same step; a CV changed meanwhile is refused. Answers the card.
/// </summary>
public sealed record ReplaceCvCommand(Guid CandidateId, Guid CvId, byte[] File) : IRequest<CandidateCvView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The file never reaches a log line (AC-9): its length only.</summary>
    public override string ToString() => $"{nameof(ReplaceCvCommand)} {{ CandidateId = {CandidateId}, CvId = {CvId}, Length = {File?.Length ?? 0} }}";
}

public sealed class ReplaceCvCommandHandler(CvAttachment attachment, CvReading reading) : IRequestHandler<ReplaceCvCommand, CandidateCvView>
{
    public async Task<CandidateCvView> Handle(ReplaceCvCommand request, CancellationToken cancellationToken)
    {
        await attachment.ReplaceAsync(request.CandidateId, request.CvId, request.File ?? [], cancellationToken);
        return await reading.ViewAsync(request.CandidateId, CancellationToken.None);
    }
}
