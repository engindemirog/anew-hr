using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to an application: who made it, when, which application of which candidate on which position,
/// what kind, and the stage after (spec 0010, Requirement 9; S6). Append-only like the other change records;
/// it holds ids and the stage only, no personal data.
/// </summary>
public sealed class ApplicationChangeRecord : ITenantOwned
{
    private ApplicationChangeRecord()
    {
    }

    public ApplicationChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid applicationId, Guid candidateId, Guid positionId, ApplicationChangeKind kind, DateTimeOffset at, ApplicationStage newStage, Guid? importEntryId = null)
    {
        if (importEntryId is not null && kind != ApplicationChangeKind.Created)
        {
            throw new ArgumentException("Only a creation names the import that made it.", nameof(importEntryId));
        }

        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        ApplicationId = applicationId;
        CandidateId = candidateId;
        PositionId = positionId;
        Kind = kind;
        At = at;
        NewStage = newStage;
        ImportEntryId = importEntryId;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid ApplicationId { get; }

    public Guid CandidateId { get; }

    public Guid PositionId { get; }

    public ApplicationChangeKind Kind { get; }

    public DateTimeOffset At { get; }

    public ApplicationStage NewStage { get; }

    /// <summary>
    /// The audit log entry of the import that created it (spec 0022, Clarify, Recorded): set only on
    /// <see cref="ApplicationChangeKind.Created"/> of an imported application; empty for one recorded by hand.
    /// </summary>
    public Guid? ImportEntryId { get; }
}
