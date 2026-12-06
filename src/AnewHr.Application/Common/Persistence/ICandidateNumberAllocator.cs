namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The next candidate number of an organization (spec 0010, AC-1, AC-2). It runs inside the creating
/// transaction and holds the organization's counter until commit: parallel creators wait, a rollback gives
/// the number back, so numbers are distinct and have no gap.
/// </summary>
public interface ICandidateNumberAllocator
{
    Task<int> NextAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes <paramref name="count"/> consecutive numbers at once and answers the first (spec 0022, plan A-4): one statement,
    /// holding the counter like <see cref="NextAsync"/>, so an import and every other creation of the organization wait in
    /// turn, and a rollback gives every number back.
    /// </summary>
    Task<int> ReserveAsync(Guid tenantId, int count, CancellationToken cancellationToken);
}
