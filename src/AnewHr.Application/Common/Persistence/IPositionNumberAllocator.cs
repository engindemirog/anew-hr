namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The next position number of an organization and year (spec 0008, AC-1, AC-2). It runs inside the
/// creating transaction and holds the organization's counter for that year until commit: parallel
/// creators wait, a rollback gives the number back, so numbers are distinct and have no gap.
/// </summary>
public interface IPositionNumberAllocator
{
    Task<int> NextAsync(Guid tenantId, int year, CancellationToken cancellationToken);
}
