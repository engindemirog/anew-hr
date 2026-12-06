namespace AnewHr.Application.Common.Security;

/// <summary>
/// At most <see cref="CallsPerWindow"/> calls per key per <see cref="Window"/> (spec 0023, Clarify, Rate limit; AC-8).
/// One key's traffic never touches another key's count. Counted per serving process (B-177).
/// </summary>
public interface IIntegrationRateLimiter
{
    public const int CallsPerWindow = 60;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Takes one call of the key's window, or answers how long until the window ends.</summary>
    bool TryAcquire(Guid keyId, DateTimeOffset now, out TimeSpan retryAfter);
}

/// <summary>
/// Plan 0023, A-7: a fixed window on the injected clock — it starts with a key's first call and lasts
/// <see cref="IIntegrationRateLimiter.Window"/>; the BCL limiter's own timer runs on the wall clock. A singleton: the
/// counts live as long as the process.
/// </summary>
public sealed class IntegrationRateLimiter : IIntegrationRateLimiter
{
    /// <summary>Past this many keys, windows that ended are dropped (keys are few: at most 10 active per organization).</summary>
    public const int PruneAbove = 1_000;

    private readonly Dictionary<Guid, (DateTimeOffset Start, int Calls)> _windows = [];

    private readonly Lock _lock = new();

    public int Tracked
    {
        get
        {
            lock (_lock)
            {
                return _windows.Count;
            }
        }
    }

    public bool TryAcquire(Guid keyId, DateTimeOffset now, out TimeSpan retryAfter)
    {
        lock (_lock)
        {
            if (_windows.Count > PruneAbove)
            {
                foreach (Guid ended in _windows.Where(w => now - w.Value.Start >= IIntegrationRateLimiter.Window).Select(w => w.Key).ToList())
                {
                    _windows.Remove(ended);
                }
            }

            if (!_windows.TryGetValue(keyId, out (DateTimeOffset Start, int Calls) window) || now - window.Start >= IIntegrationRateLimiter.Window || now < window.Start)
            {
                window = (now, 0);
            }

            if (window.Calls >= IIntegrationRateLimiter.CallsPerWindow)
            {
                TimeSpan left = window.Start + IIntegrationRateLimiter.Window - now;
                retryAfter = TimeSpan.FromSeconds(Math.Max(1, Math.Ceiling(left.TotalSeconds)));
                return false;
            }

            _windows[keyId] = (window.Start, window.Calls + 1);
            retryAfter = TimeSpan.Zero;
            return true;
        }
    }
}
