using AnewHr.Application.Features.Applications;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>Applications of the current tenant only (tenant filter, A7).</summary>
public interface IApplicationRepository
{
    /// <summary>
    /// Holds the position's row in share mode until the transaction ends (<c>SELECT status … FOR SHARE</c>, the
    /// tenant written explicitly) and answers its status; none for an id outside the organization. A close waits
    /// for it, and a waiting share lock reads a close committed meanwhile, so no application lands on a closed
    /// position (spec 0010, AC-6; plan 0010, Risks). It does not change the position's version.
    /// </summary>
    Task<PositionStatus?> ShareLockPositionAsync(Guid positionId, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts the application unless the candidate already applied to the position (the unique index decides,
    /// <c>ON CONFLICT DO NOTHING</c>): answers whether it was inserted. A second identical add in parallel waits
    /// for the first and then finds it (AC-6).
    /// </summary>
    Task<bool> AddIfAbsentAsync(JobApplication application, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the application of a candidate created in the same transaction (spec 0022, plan A-5): nobody can have added it
    /// before, so no upsert is needed; it is saved with the unit of work.
    /// </summary>
    void Add(JobApplication application);

    /// <summary>The position's applications, active and archived, as the board counts them (spec 0022, Clarify, Limits).</summary>
    Task<int> CountForPositionAsync(Guid positionId, CancellationToken cancellationToken);

    /// <summary>
    /// The position's applications as every screening view shows them: masked, projected straight from the
    /// database into <see cref="MaskedApplicationView"/>; no candidate's name or contact data is ever read
    /// (BR-04, S2, AC-7). Newest first.
    /// </summary>
    Task<IReadOnlyList<MaskedApplicationView>> ListMaskedForPositionAsync(Guid positionId, CancellationToken cancellationToken);

    /// <summary>The candidate's applications with each position's id and title, newest first (the candidate record, HR only).</summary>
    Task<IReadOnlyList<CandidateApplication>> ListForCandidateAsync(Guid candidateId, CancellationToken cancellationToken);
}
