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

/// <summary>
/// One application on a position's pipeline, masked for every role, HR included (spec 0011, Requirement 6; BR-04,
/// S2): the application's id, the candidate's business id, the stage, the masked flag, the applied time, the time it
/// entered its stage, and its archive state. No name, no contact data: the server leaves them out.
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
    ArchiveReason? ArchiveReason);

/// <summary>A position's pipeline: the position's heading and its applications, oldest first (the client groups them by stage and archive state).</summary>
public sealed record PositionPipelineView(Guid PositionId, string PositionBusinessId, string PositionTitle, PositionStatus PositionStatus, IReadOnlyList<PipelineCardView> Applications);

/// <summary>
/// One line of an application's history (spec 0011, Requirement 6): when, who (a staff member's name, never the
/// candidate's), what, from and to, the archive reason, and the rationale exactly as written.
/// </summary>
public sealed record HistoryLineView(DateTimeOffset At, string ActorName, ApplicationHistoryAction Action, ApplicationStage? FromStage, ApplicationStage ToStage, ArchiveReason? ArchiveReason, string? Rationale)
{
    /// <summary>The rationale is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(HistoryLineView)} {{ At = {At:O}, Action = {Action} }}";
}

/// <summary>
/// An application as its screen shows it (spec 0011, Requirement 6), masked: the candidate's business id, the
/// position, the stage, the applied time, the archive state, whether the candidate's retention end has passed
/// (a flag, never the date), the <see cref="Version"/> a decision sends back, and the full history oldest first.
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
    IReadOnlyList<HistoryLineView> History)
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
            [.. lines.Select(l => new HistoryLineView(l.At, names.GetValueOrDefault(l.ActorUserId, string.Empty), l.Action, l.FromStage, l.ToStage, l.ArchiveReason, l.Rationale))]);
    }
}
