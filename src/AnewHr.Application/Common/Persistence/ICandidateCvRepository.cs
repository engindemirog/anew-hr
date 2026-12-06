using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>A CV as its card shows it, without the sealed parts (spec 0015, Requirement 1).</summary>
public sealed record StoredCvSummary(Guid Id, CvFormat Format, int SizeBytes, int? PageCount, CvTextState TextState, CvArrival Arrival, DateTimeOffset UploadedAt, Guid UploadedByUserId);

/// <summary>
/// The current CV of the signed-in organization's candidates (spec 0015): an ordinary table, one row per candidate.
/// Replacing or removing a CV deletes its row (a real deletion, S3); every read goes through the tenant filter (A7).
/// </summary>
public interface ICandidateCvRepository
{
    /// <summary>Adds a CV; saving it while the candidate already has one is a uniqueness conflict.</summary>
    void Add(CandidateCv cv);

    /// <summary>The candidate's current CV without its sealed parts; none when the candidate has no CV.</summary>
    Task<StoredCvSummary?> SummaryAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>The candidate's CV with this id, sealed parts included, read only; none when it is not the current one.</summary>
    Task<CandidateCv?> FindAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken);

    /// <summary>
    /// Holds the candidate's CV row for the rest of the transaction (<c>SELECT … FOR UPDATE</c>, the tenant written
    /// explicitly) and answers its id as committed now; none when the candidate has no CV. A replace and a remove of one
    /// CV queue here, and the second then sees the first's result (spec 0015, AC-6).
    /// </summary>
    Task<Guid?> LockCurrentAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>Deletes the CV row at once, inside the current transaction (the sealed original and text go with it).</summary>
    Task DeleteAsync(Guid cvId, CancellationToken cancellationToken);
}
