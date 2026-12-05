namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The next candidate number of an organization (spec 0010, AC-1, AC-2). It runs inside the creating
/// transaction and holds the organization's counter until commit: parallel creators wait, a rollback gives
/// the number back, so numbers are distinct and have no gap.
/// </summary>
public interface ICandidateNumberAllocator
{
    Task<int> NextAsync(Guid tenantId, CancellationToken cancellationToken);
}
