namespace AnewHr.Domain.Identity;

/// <summary>
/// Consecutive failed sign-ins per normalized e-mail, whether or not the e-mail belongs to a login,
/// so the locked answer never reveals whether an account exists (spec 0002, Requirement 3).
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

    public bool IsLockedAt(DateTimeOffset now) => LockedUntil is { } until && now < until;

    public void RecordFailure(DateTimeOffset now)
    {
        if (LockedUntil is { } until && now >= until)
        {
            ConsecutiveFailures = 0;
            LockedUntil = null;
        }

        ConsecutiveFailures++;
        if (ConsecutiveFailures >= FailureLimit)
        {
            LockedUntil = now + LockDuration;
        }
    }

    public void Reset()
    {
        ConsecutiveFailures = 0;
        LockedUntil = null;
    }
}
