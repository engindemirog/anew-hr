namespace AnewHr.Application.Common.Errors;

/// <summary>Too many calls of one integration key in its window (spec 0023, AC-8): answered 429 with <c>Retry-After</c>.</summary>
public sealed class RateLimitedException(TimeSpan retryAfter) : Exception(Code)
{
    public const string Code = "integration.rate-limited";

    /// <summary>Whole seconds, at least one.</summary>
    public TimeSpan RetryAfter { get; } = retryAfter;
}
