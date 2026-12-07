using AnewHr.Application.Common.Security;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.IntegrationKeys;

/// <summary>Spec 0023, AC-8 (plan A-7): 60 calls per key per minute on the injected clock; keys never share a count.</summary>
public sealed class IntegrationRateLimiterTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));
    private readonly IntegrationRateLimiter _limiter = new();

    private bool Call(Guid key, out TimeSpan retryAfter) => _limiter.TryAcquire(key, _clock.GetUtcNow(), out retryAfter);

    [Fact]
    public void AC8_the_61st_call_within_a_minute_is_refused_with_the_seconds_left()
    {
        Guid key = Guid.CreateVersion7();
        for (int i = 0; i < 60; i++)
        {
            Call(key, out _).ShouldBeTrue($"call {i + 1}");
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }

        // 30 s of the window have passed: 30 s are left.
        Call(key, out TimeSpan retryAfter).ShouldBeFalse();
        retryAfter.ShouldBe(TimeSpan.FromSeconds(30));
        _clock.Advance(TimeSpan.FromSeconds(29.2));
        Call(key, out retryAfter).ShouldBeFalse();
        retryAfter.ShouldBe(TimeSpan.FromSeconds(1), "rounded up, never zero");
    }

    [Fact]
    public void AC8_after_the_wait_the_key_is_answered_again_with_a_fresh_window()
    {
        Guid key = Guid.CreateVersion7();
        for (int i = 0; i < 60; i++)
        {
            Call(key, out _).ShouldBeTrue();
        }

        Call(key, out TimeSpan retryAfter).ShouldBeFalse();
        retryAfter.ShouldBe(TimeSpan.FromSeconds(60));
        _clock.Advance(TimeSpan.FromSeconds(59.999));
        Call(key, out _).ShouldBeFalse("the window has not passed yet");
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        for (int i = 0; i < 60; i++)
        {
            Call(key, out _).ShouldBeTrue($"new window, call {i + 1}");
        }

        Call(key, out _).ShouldBeFalse();
    }

    [Fact]
    public void AC8_one_key_s_traffic_never_slows_another_key()
    {
        Guid busy = Guid.CreateVersion7();
        Guid quiet = Guid.CreateVersion7();
        for (int i = 0; i < 60; i++)
        {
            Call(busy, out _).ShouldBeTrue();
        }

        Call(busy, out _).ShouldBeFalse();
        for (int i = 0; i < 60; i++)
        {
            Call(quiet, out _).ShouldBeTrue($"the second key's call {i + 1}");
        }
    }

    [Fact]
    public void A_refused_call_does_not_extend_the_window()
    {
        Guid key = Guid.CreateVersion7();
        for (int i = 0; i < 60; i++)
        {
            Call(key, out _).ShouldBeTrue();
        }

        for (int i = 0; i < 100; i++)
        {
            Call(key, out _).ShouldBeFalse();
            _clock.Advance(TimeSpan.FromMilliseconds(100));
        }

        _clock.Advance(TimeSpan.FromSeconds(50));
        Call(key, out _).ShouldBeTrue("the window ended 60 s after its first call");
    }

    [Fact]
    public void Ended_windows_are_dropped_once_the_table_is_large()
    {
        for (int i = 0; i <= IntegrationRateLimiter.PruneAbove; i++)
        {
            Call(Guid.CreateVersion7(), out _).ShouldBeTrue();
        }

        _limiter.Tracked.ShouldBe(IntegrationRateLimiter.PruneAbove + 1);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Call(Guid.CreateVersion7(), out _).ShouldBeTrue();
        _limiter.Tracked.ShouldBe(1);
    }
}
