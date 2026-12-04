namespace AnewHr.Domain.Identity;

/// <summary>
/// Consecutive failed sign-ins per normalized e-mail, whether or not the e-mail belongs to a login,
/// so the locked answer never reveals whether an account exists (spec 0002, Requirement 3).
/// An attempt is reserved before the password is checked; the persistence layer performs these
/// same rules in one atomic statement each (review round 1, H-1). These methods are the reference
/// model: `SignInThrottleRepository` mirrors them in SQL and the unit-test double runs them; a change
/// here must be made in both, and `SignInLockEndpointTests` proves the SQL (review round 2).
/// </summary>
public sealed class SignInThrottle
{
    public const int FailureLimit = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private SignInThrottle()
    {
        NormalizedEmail = string.Empty;
    }

    public SignInThrottle(string normalizedEmail)
    {
        NormalizedEmail = normalizedEmail;
    }

    public string NormalizedEmail { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>Counts an attempt; an expired lock starts a new series. Returns the attempt's number.</summary>
    public int ReserveAttempt(DateTimeOffset now)
    {
        if (LockedUntil is { } until && now >= until)
        {
            ConsecutiveFailures = 0;
            LockedUntil = null;
        }

        ConsecutiveFailures++;
        if (ConsecutiveFailures > FailureLimit && LockedUntil is null)
        {
            LockedUntil = now + LockDuration;
        }

        return ConsecutiveFailures;
    }

    public void LockFrom(DateTimeOffset now)
    {
        if (LockedUntil is null || now >= LockedUntil)
        {
            LockedUntil = now + LockDuration;
        }
    }

    /// <summary>Takes back the attempt of a correct password whose second step is still due (spec 0004).</summary>
    public void Forgive()
    {
        if (LockedUntil is null && ConsecutiveFailures > 0)
        {
            ConsecutiveFailures--;
        }
    }

    public void Reset()
    {
        ConsecutiveFailures = 0;
        LockedUntil = null;
    }
}
