namespace AnewHr.Domain.Integrations;

/// <summary>
/// When a failed delivery is tried again (spec 0024, Clarify, Delivery; AC-5): 1 minute, 5 minutes, 30 minutes, 2 hours
/// and 6 hours after the failed attempt — at most 6 attempts over about 9 hours — then the delivery is <i>Failed</i>.
/// </summary>
public static class WebhookRetrySchedule
{
    public const int MaxAttempts = 6;

    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(2),
        TimeSpan.FromHours(6),
    ];

    /// <summary>The wait before the next attempt after <paramref name="attemptsMade"/> failed ones; none when none is left.</summary>
    public static TimeSpan? DelayAfter(int attemptsMade)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptsMade, 1);
        return attemptsMade < MaxAttempts ? Delays[attemptsMade - 1] : null;
    }
}
