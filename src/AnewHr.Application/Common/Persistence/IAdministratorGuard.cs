namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Keeps at least one active Administrator in an organization even when two Administrators act at the
/// same moment (spec 0005, Requirement 7, AC-8). Both calls run inside one transaction
/// (<see cref="IUnitOfWork.InTransactionAsync{T}"/>): the lock makes every change that can remove an
/// Administrator wait for the previous one to commit, so each counts what the other left.
/// </summary>
public interface IAdministratorGuard
{
    /// <summary>Holds the organization's row lock until the transaction ends.</summary>
    Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Holds the user's row for update until the transaction ends, before their sessions are ended: a
    /// sign-in that already read the user under its shared lock stores its session first, and the
    /// ending then sees it; a later sign-in waits and reads the new state (review round 1, H-1).
    /// </summary>
    Task LockUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether an active Administrator other than <paramref name="userId"/> exists in the current tenant.</summary>
    Task<bool> HasAnotherActiveAdministratorAsync(Guid userId, CancellationToken cancellationToken);
}
