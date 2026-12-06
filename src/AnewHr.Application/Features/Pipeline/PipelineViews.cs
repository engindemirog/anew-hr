using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Pipeline;

/// <summary>What a history line says happened (spec 0011, User experience, History).</summary>
public enum ApplicationHistoryAction
{
    /// <summary>Added in Screening (spec 0010's record).</summary>
    Added,
    Moved,
    Archived,
    Restored,
}

/// <summary>What the Application screen shows of the candidate's CV (spec 0015, Requirement 8): its state only, never its content.</summary>
public enum CvEvidenceState
{
    /// <summary>The candidate has no CV.</summary>
    None,

    /// <summary>CV on file, its text read.</summary>
    TextRead,

    /// <summary>CV on file, no text found in it.</summary>
    NoTextFound,
}

/// <summary>
/// One application on a position's pipeline, masked for every role, HR included (spec 0011, Requirement 6; BR-04,
/// S2): the application's id, the candidate's business id, the stage, the masked flag, the applied time, the time it
/// entered its stage, and its archive state. No name, no contact data: the server leaves them out. Spec 0020: the
/// <see cref="Version"/> a bulk move sends back for it, and whether its candidate's retention end has passed (a flag,
/// never the date), so the Move several list shows it unavailable.
/// </summary>
public sealed record PipelineCardView(
    Guid Id,
    string CandidateBusinessId,
    ApplicationStage Stage,
    bool Masked,
    DateTimeOffset AppliedAt,
    DateTimeOffset InStageSince,
    bool Archived,
    DateTimeOffset? ArchivedAt,
    ArchiveReason? ArchiveReason,
    uint Version,
    bool RetentionEnded);

/// <summary>A position's pipeline: the position's heading and its applications, oldest first (the client groups them by stage and archive state).</summary>
public sealed record PositionPipelineView(Guid PositionId, string PositionBusinessId, string PositionTitle, PositionStatus PositionStatus, IReadOnlyList<PipelineCardView> Applications);

/// <summary>
/// One line of an application's history (spec 0011, Requirement 6): when, who (a staff member's name, never the
/// candidate's), what, from and to, the archive reason, and the rationale exactly as written. Spec 0020: a forward
/// move's reason (its note is <see cref="Rationale"/>, none when not written) and, for a bulk move, its batch's size.
/// </summary>
public sealed record HistoryLineView(DateTimeOffset At, string ActorName, ApplicationHistoryAction Action, ApplicationStage? FromStage, ApplicationStage ToStage, ArchiveReason? ArchiveReason, string? Rationale, MoveReason? MoveReason = null, int? BatchSize = null)
{
    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(HistoryLineView)} {{ At = {At:O}, Action = {Action} }}";
}

/// <summary>
/// An application as its screen shows it (spec 0011, Requirement 6), masked: the candidate's business id, the
/// position, the stage, the applied time, the archive state, whether the candidate's retention end has passed
/// (a flag, never the date), the <see cref="Version"/> a decision sends back, and the full history oldest first.
/// Spec 0015: the candidate's CV evidence state and its upload time, and nothing else of the CV (Requirement 8).
/// </summary>
public sealed record ApplicationView(
    Guid Id,
    string CandidateBusinessId,
    Guid PositionId,
    string PositionBusinessId,
    string PositionTitle,
    ApplicationStage Stage,
    bool Masked,
    DateTimeOffset AppliedAt,
    DateTimeOffset InStageSince,
    bool Archived,
    DateTimeOffset? ArchivedAt,
    ArchiveReason? ArchiveReason,
    bool RetentionEnded,
    uint Version,
    IReadOnlyList<HistoryLineView> History,
    CvEvidenceState Evidence,
    DateTimeOffset? EvidenceUploadedAt)
{
    /// <summary>The history holds rationales, user content: the text form names the application only.</summary>
    public override string ToString() => $"{nameof(ApplicationView)} {{ Id = {Id}, CandidateBusinessId = {CandidateBusinessId}, Stage = {Stage}, Archived = {Archived} }}";
}

/// <summary>Builds <see cref="ApplicationView"/> for the application screen and for every decision's answer.</summary>
public sealed class ApplicationViews(IPipelineRepository pipeline, IStaffDirectory staff, TimeProvider timeProvider)
{
    /// <summary>Today's UTC date: the retention end is compared with it as spec 0010 does.</summary>
    public DateOnly Today => Candidates.CandidateDates.Today(timeProvider);

    public async Task<ApplicationView> ViewAsync(PipelineApplication found, CancellationToken cancellationToken)
    {
        JobApplication application = found.Application;
        IReadOnlyList<StoredHistoryLine> lines = await pipeline.ListHistoryAsync(application.Id, cancellationToken);
        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([.. lines.Select(l => l.ActorUserId).Distinct()], cancellationToken);
        (CvEvidenceState evidence, DateTimeOffset? uploadedAt) = await pipeline.EvidenceAsync(application.CandidateId, cancellationToken);
        return new ApplicationView(
            application.Id,
            found.CandidateBusinessId,
            application.PositionId,
            found.PositionBusinessId,
            found.PositionTitle,
            application.Stage,
            application.Masked,
            application.AppliedAt,
            application.InStageSince,
            application.IsArchived,
            application.ArchivedAt,
            application.ArchiveReason,
            found.RetentionEndsOn < Today,
            pipeline.VersionOf(application),
            [.. lines.Select(l => new HistoryLineView(l.At, names.GetValueOrDefault(l.ActorUserId, string.Empty), l.Action, l.FromStage, l.ToStage, l.ArchiveReason, l.Rationale, l.MoveReason, l.BatchSize))],
            evidence,
            uploadedAt);
    }
}
