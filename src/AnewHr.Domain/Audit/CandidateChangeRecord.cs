using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a candidate: who made it, when, to which candidate, what kind, and the consent status
/// before and after (spec 0010, Requirement 9; S6). Like <see cref="PositionChangeRecord"/> it only grows:
/// this type cannot change once made, the repository only appends, and the database refuses UPDATE, DELETE
/// and TRUNCATE on its table. It holds no personal data: no name, no contact data and no date the candidate
/// gave (S3), so anonymizing a candidate later never touches a record.
/// </summary>
public sealed class CandidateChangeRecord : ITenantOwned
{
    private CandidateChangeRecord()
    {
    }

    public CandidateChangeRecord(Guid id, Guid tenantId, Guid actorUserId, Guid candidateId, CandidateChangeKind kind, DateTimeOffset at, ConsentStatus? oldConsentStatus, ConsentStatus newConsentStatus, Guid? importEntryId = null)
    {
        if (importEntryId is not null && kind != CandidateChangeKind.Created)
        {
            throw new ArgumentException("Only a creation names the import that made it.", nameof(importEntryId));
        }

        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        CandidateId = candidateId;
        Kind = kind;
        At = at;
        OldConsentStatus = oldConsentStatus;
        NewConsentStatus = newConsentStatus;
        ImportEntryId = importEntryId;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid CandidateId { get; }

    public CandidateChangeKind Kind { get; }

    public DateTimeOffset At { get; }

    /// <summary>None for <see cref="CandidateChangeKind.Created"/>: there was no status before.</summary>
    public ConsentStatus? OldConsentStatus { get; }

    public ConsentStatus NewConsentStatus { get; }

    /// <summary>
    /// The audit log entry of the import that created it (spec 0022, Clarify, Recorded): set only on
    /// <see cref="CandidateChangeKind.Created"/> of an imported candidate; empty for one recorded by hand.
    /// </summary>
    public Guid? ImportEntryId { get; }
}
