using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// A candidate on a position (spec 0010, Clarify, Applications): it starts in <see cref="ApplicationStage.Screening"/>,
/// masked, with the time HR added it; nothing changes its stage in this slice (BR-01). Named <c>JobApplication</c>,
/// not <c>Application</c>: inside every <c>AnewHr.*</c> project that name resolves to the <c>AnewHr.Application</c>
/// namespace (Known traps, namespace shadowing; plan 0010, amendment A-2). The table is <c>applications</c>.
/// </summary>
public sealed class JobApplication : ITenantOwned
{
    private JobApplication()
    {
    }

    public static JobApplication Create(Guid id, Guid tenantId, Guid candidateId, Guid positionId, Guid createdByUserId, DateTimeOffset now) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            CandidateId = candidateId,
            PositionId = positionId,
            Stage = ApplicationStage.Screening,
            Masked = true,
            AppliedAt = now,
            CreatedByUserId = createdByUserId,
        };

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CandidateId { get; private set; }

    public Guid PositionId { get; private set; }

    public ApplicationStage Stage { get; private set; }

    /// <summary>
    /// Always true in this slice: every view of an application shows the candidate's business id, never their
    /// name or contact data (BR-04, S2). Unmasking needs a human-approved interview decision (backlog B-59).
    /// </summary>
    public bool Masked { get; private set; }

    public DateTimeOffset AppliedAt { get; private set; }

    public Guid CreatedByUserId { get; private set; }
}
