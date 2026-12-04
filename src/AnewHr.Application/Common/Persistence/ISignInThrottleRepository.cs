namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Failed-attempt counting per normalized e-mail. Each call is one atomic statement, so parallel
/// sign-ins cannot lose an update or slip past the lock (spec 0002, review round 1, H-1).
/// </summary>
public interface ISignInThrottleRepository
{
    /// <summary>
    /// Counts this attempt before the password is checked and returns its number in the current
    /// series. A number above the limit means the login is locked.
    /// </summary>
    Task<int> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Locks the login for the lock duration from <paramref name="now"/>, unless it already is.</summary>
    Task LockAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ends the series after a successful sign-in.</summary>
    Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken);
}
