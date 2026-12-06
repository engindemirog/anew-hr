namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>
/// Recruiting's published read of a CV's masked evidence text (spec 0016; A5): the one way another module — the match
/// matrix — reaches a CV's words, and only the masked ones (S2, S7). Implemented by <see cref="CvReading"/>.
/// </summary>
public interface IMaskedCvTextReader
{
    Task<MaskedCvText> MaskedPagesAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken);
}
