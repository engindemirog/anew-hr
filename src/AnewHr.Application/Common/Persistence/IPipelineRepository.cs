using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// An application as the pipeline's write path needs it (spec 0011): the application itself, tracked for the
/// change; its candidate's business id and retention end (never the name or contact data, S2); and the
/// position's business id and title for the answer.
/// </summary>
public sealed record PipelineApplication(JobApplication Application, string CandidateBusinessId, DateOnly RetentionEndsOn, string PositionBusinessId, string PositionTitle)
{
    /// <summary>The retention end is a date about the candidate: the text form leaves it out.</summary>
    public override string ToString() => $"{nameof(PipelineApplication)} {{ Id = {Application.Id}, CandidateBusinessId = {CandidateBusinessId} }}";
}

/// <summary>
/// One line of an application's history as stored: 0010's "added" record or an audit log entry with its
/// rationale. <see cref="ActorUserId"/> is resolved to a staff name by the caller. Spec 0020: a forward move's
/// reason, and for a bulk move the number of applications its batch moved; the rationale is a forward move's note
/// when one was written, none otherwise.
/// </summary>
public sealed record StoredHistoryLine(DateTimeOffset At, Guid ActorUserId, ApplicationHistoryAction Action, ApplicationStage? FromStage, ApplicationStage ToStage, ArchiveReason? ArchiveReason, string? Rationale, MoveReason? MoveReason = null, int? BatchSize = null)
{
    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(StoredHistoryLine)} {{ At = {At:O}, Action = {Action} }}";
}

/// <summary>Applications on the pipeline, of the current tenant only (tenant filter, A7).</summary>
public interface IPipelineRepository
{
    /// <summary>The most applications a position's pipeline shows, oldest first (spec 0011, Limits; B-69).</summary>
    public const int PipelineLimit = 500;

    /// <summary>
    /// Holds the application's row until the transaction ends (<c>SELECT … FOR UPDATE</c>, the tenant written
    /// explicitly): two decisions on one application queue here, and the second then reads the first's result
    /// (spec 0011, AC-5). An id outside the organization holds nothing.
    /// </summary>
    Task LockAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>
    /// Holds every given application's row until the transaction ends, in <b>one statement ordered by id</b>
    /// (<c>SELECT … ORDER BY id FOR UPDATE</c>, the tenant written explicitly): two bulk moves over overlapping
    /// applications, or a bulk move and a single move, acquire in the same order, so one waits and none deadlocks
    /// (spec 0020, AC-6). Ids outside the organization hold nothing.
    /// </summary>
    Task LockManyAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken);

    /// <summary>The given applications, tracked for a change, whose positions are inside <paramref name="scope"/>; any other is left out exactly as an unknown id.</summary>
    Task<IReadOnlyList<PipelineApplication>> FindManyAsync(IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The application, tracked for a change, if its position is inside <paramref name="scope"/> (the row rule of
    /// spec 0008): any other is not found exactly as an unknown id (AC-7).
    /// </summary>
    Task<PipelineApplication?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken);

    /// <summary>The version the application was loaded with (PostgreSQL <c>xmin</c>): a decision based on an older one is refused.</summary>
    uint VersionOf(JobApplication application);

    /// <summary>
    /// The position's applications, active and archived, masked: projected straight from the database, reading
    /// only the candidate's business id (S2). Oldest application first, at most <see cref="PipelineLimit"/>. Spec 0020:
    /// each with its version and whether its candidate's retention end is before <paramref name="today"/> (a flag).
    /// </summary>
    Task<IReadOnlyList<PipelineCardView>> ListForPositionAsync(Guid positionId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>The application's history, oldest first: its "added" record, then its audit log entries in the order written.</summary>
    Task<IReadOnlyList<StoredHistoryLine>> ListHistoryAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>The candidate's CV evidence state and upload time (spec 0015, Requirement 8): read from the CV row's metadata only, never its sealed parts.</summary>
    Task<(CvEvidenceState State, DateTimeOffset? UploadedAt)> EvidenceAsync(Guid candidateId, CancellationToken cancellationToken);
}
