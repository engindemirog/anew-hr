using AnewHr.Domain.Integrations;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-5: 1 min, 5 min, 30 min, 2 h, 6 h after a failed attempt; none after the 6th.</summary>
public sealed class WebhookRetryScheduleTests
{
    [Fact]
    public void AC5_the_waits_after_each_failed_attempt_and_none_after_the_sixth()
    {
        Enumerable.Range(1, 6).Select(WebhookRetrySchedule.DelayAfter).ShouldBe(
            [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6), null]);
        WebhookRetrySchedule.MaxAttempts.ShouldBe(6);
        Enumerable.Range(1, 5).Sum(n => WebhookRetrySchedule.DelayAfter(n)!.Value.TotalMinutes).ShouldBe(516, "about 9 hours in all");
        Should.Throw<ArgumentOutOfRangeException>(() => WebhookRetrySchedule.DelayAfter(0));
    }
}
