using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The candidate's current CV as the matrix needs it: its id, format and text state, never its content.</summary>
public sealed record MatchSubjectCv(Guid Id, CvFormat Format, CvTextState TextState);

/// <summary>
/// An application as the match matrix reads it (spec 0016): the application and its archive state, the candidate's id,
/// business id and retention end (never the name or contact data, S2), the position's status, criteria in their order and
/// criteria revision, and the candidate's current CV, if any.
/// </summary>
public sealed record MatchSubject(
    Guid ApplicationId,
    Guid CandidateId,
    string CandidateBusinessId,
    DateOnly RetentionEndsOn,
    bool Archived,
    Guid PositionId,
    PositionStatus PositionStatus,
    int CriteriaRevision,
    IReadOnlyList<MatchCriterion> Criteria,
    MatchSubjectCv? Cv)
{
    /// <summary>The retention end is a date about the candidate: the text form leaves it out.</summary>
    public override string ToString() => $"{nameof(MatchSubject)} {{ ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId} }}";
}

/// <summary>
/// The match matrix's read port onto Recruiting's applications, positions, criteria and CV metadata (spec 0016; A5: a
/// projection, never Recruiting's entities or repositories). Current organization only (A7); the row rule of spec 0008
/// in the query itself, so an application of a position not naming a Hiring Manager is not found exactly as an unknown one.
/// </summary>
public interface IMatchSubjectReader
{
    Task<MatchSubject?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>The criteria with these ids, removed ones included (an assessment keeps the rows of what it read).</summary>
    Task<IReadOnlyDictionary<Guid, MatchCriterion>> CriteriaAsync(IReadOnlyCollection<Guid> criterionIds, CancellationToken cancellationToken);
}
