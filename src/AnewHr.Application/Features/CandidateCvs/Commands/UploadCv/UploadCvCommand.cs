using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Commands.UploadCv;

/// <summary>
/// HR uploads a CV for a candidate who has none (spec 0015, Requirement 1, AC-1): HR Specialists and HR Managers only,
/// decided before any lookup (Requirement 7). The file is checked, read and masked by <see cref="CvAttachment"/>.
/// Answers the candidate's CV card.
/// </summary>
public sealed record UploadCvCommand(Guid CandidateId, byte[] File) : IRequest<CandidateCvView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The file never reaches a log line (AC-9): its length only.</summary>
    public override string ToString() => $"{nameof(UploadCvCommand)} {{ CandidateId = {CandidateId}, Length = {File?.Length ?? 0} }}";
}

public sealed class UploadCvCommandHandler(CvAttachment attachment, CvReading reading) : IRequestHandler<UploadCvCommand, CandidateCvView>
{
    public async Task<CandidateCvView> Handle(UploadCvCommand request, CancellationToken cancellationToken)
    {
        await attachment.AttachAsync(request.CandidateId, request.File ?? [], CvArrival.Upload, cancellationToken);
        return await reading.ViewAsync(request.CandidateId, CancellationToken.None);
    }
}
