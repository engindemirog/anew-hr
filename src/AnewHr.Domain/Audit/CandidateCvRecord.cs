using AnewHr.Domain.Common;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Domain.Audit;

/// <summary>
/// One change to a candidate's CV (spec 0015, Requirement 9; S6): who, when, which candidate and CV, what kind, how the
/// CV arrived, its format and text state. Like the other records of changes it only grows: this type cannot change once
/// made, the port only appends, and the database refuses UPDATE, DELETE and TRUNCATE on its table. It holds no file, no
/// file name, no size and no text (S3). <see cref="CvId"/> names the CV the change was about, even once it is deleted.
/// </summary>
public sealed class CandidateCvRecord : ITenantOwned
{
    private CandidateCvRecord()
    {
    }

    public CandidateCvRecord(Guid id, Guid tenantId, Guid actorUserId, Guid candidateId, Guid cvId, CandidateCvRecordKind kind, CvArrival arrival, CvFormat format, CvTextState textState, DateTimeOffset at)
    {
        Id = id;
        TenantId = tenantId;
        ActorUserId = actorUserId;
        CandidateId = candidateId;
        CvId = cvId;
        Kind = kind;
        Arrival = arrival;
        Format = format;
        TextState = textState;
        At = at.ToUniversalTime();
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public Guid ActorUserId { get; }

    public Guid CandidateId { get; }

    public Guid CvId { get; }

    public CandidateCvRecordKind Kind { get; }

    public CvArrival Arrival { get; }

    public CvFormat Format { get; }

    public CvTextState TextState { get; }

    public DateTimeOffset At { get; }

    /// <summary>The order the records were written in, also within one instant (set by the database).</summary>
    public long Sequence { get; }
}
