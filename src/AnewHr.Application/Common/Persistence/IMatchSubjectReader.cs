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
/// A position as the comparison reads it (spec 0017): its business id and title, and its current criteria (removed ones
/// left out) in the position's own order.
/// </summary>
public sealed record MatchPosition(Guid Id, string BusinessId, string Title, IReadOnlyList<MatchCriterion> Criteria);

/// <summary>An application of a position as a comparison column reads it (spec 0017): the matrix's subject, its stage and when it was added.</summary>
public sealed record MatchColumnSubject(MatchSubject Subject, ApplicationStage Stage, DateTimeOffset AppliedAt)
{
    public override string ToString() => $"{nameof(MatchColumnSubject)} {{ Subject = {Subject}, Stage = {Stage} }}";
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

    /// <summary>The position through the row rule (spec 0017), with its current criteria in its order; none when not found.</summary>
    Task<MatchPosition?> PositionAsync(Guid positionId, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The named applications that belong to this position, through the row rule, in one read (spec 0017); each subject
    /// carries the position's criteria as already read, so they are not read again. An id of another position or
    /// organization, or an unknown one, is simply absent: the caller answers "not found" on any shortfall.
    /// </summary>
    Task<IReadOnlyList<MatchColumnSubject>> ColumnsAsync(MatchPosition position, IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken);
}
