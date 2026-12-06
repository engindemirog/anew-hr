using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>Candidates of the current tenant only (tenant filter, A7).</summary>
public interface ICandidateRepository
{
    /// <summary>At most this many candidates are listed, without paging, in v1 (spec 0010, Limits; backlog B-62).</summary>
    const int ListLimit = 500;

    void Add(Candidate candidate);

    /// <summary>The candidate, tracked for a change, if it belongs to the organization.</summary>
    Task<Candidate?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Newest first by business number, at most <see cref="ListLimit"/> (spec 0010, Requirement 4).</summary>
    Task<IReadOnlyList<Candidate>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The version the candidate was loaded with: a consent change based on an older one is refused (Requirement 5).</summary>
    uint VersionOf(Candidate candidate);

    /// <summary>Whether the candidate was created by a CSV import: their creation record names an import entry (spec 0022, Requirement 5).</summary>
    Task<bool> CreatedByImportAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>
    /// Which of the given e-mail keys (letter case ignored) and phone digits belong to a candidate of the organization (spec
    /// 0022, Clarify, Duplicates): one query, tenant written explicitly, never another organization's candidates. Answers the
    /// matched keys and digits only — no candidate, no business id.
    /// </summary>
    Task<(IReadOnlySet<string> EmailKeys, IReadOnlySet<string> PhoneDigits)> MatchContactsAsync(IReadOnlyCollection<string> emailKeys, IReadOnlyCollection<string> phoneDigits, CancellationToken cancellationToken);
}
