namespace AnewHr.Persistence.Services;

/// <summary>
/// How long the start-up identity check (spec 0012, AC-8) waits for a database that is not ready yet: a transient
/// refusal (starting up, too many connections, a refused or timed-out connection) is tried again with a doubling
/// delay from <see cref="FirstDelay"/> up to <see cref="MaxDelay"/>, until <see cref="Window"/> has passed on
/// <see cref="Clock"/>. Each attempt waits at most <see cref="AttemptLimit"/> for its connection. A zero window
/// means one attempt. The clock is injected so tests move it instead of waiting (review round 1, L-1).
/// </summary>
public sealed record DatabaseConnectRetry(TimeSpan Window, TimeSpan FirstDelay, TimeSpan MaxDelay, TimeSpan AttemptLimit, TimeProvider Clock)
{
    /// <summary>About 30 seconds of retries, half a second doubling to five between them, five seconds per attempt.</summary>
    public static DatabaseConnectRetry Default { get; } = new(
        Window: TimeSpan.FromSeconds(30),
        FirstDelay: TimeSpan.FromMilliseconds(500),
        MaxDelay: TimeSpan.FromSeconds(5),
        AttemptLimit: TimeSpan.FromSeconds(5),
        Clock: TimeProvider.System);
}
