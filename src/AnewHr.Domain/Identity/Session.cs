using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>
/// A signed-in device. Its session token is single-use: continuing the session replaces it, and
/// presenting the replaced token again ends the session (spec 0002, AC-7). Only token hashes are stored.
/// </summary>
public sealed class Session : ITenantOwned
{
    /// <summary>A session unused for this long has ended (spec 0002, Requirement 4).</summary>
    public static readonly TimeSpan IdleLimit = TimeSpan.FromDays(7);

    private Session()
    {
        CurrentTokenHash = string.Empty;
    }

    public Session(Guid id, Guid tenantId, Guid userId, string tokenHash, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        CurrentTokenHash = tokenHash;
        CreatedAt = now;
        LastUsedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string CurrentTokenHash { get; private set; }

    public string? PreviousTokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) => EndedAt is null && now - LastUsedAt < IdleLimit;

    public void Rotate(string newTokenHash, DateTimeOffset now)
    {
        PreviousTokenHash = CurrentTokenHash;
        CurrentTokenHash = newTokenHash;
        LastUsedAt = now;
    }

    public void End(DateTimeOffset now) => EndedAt ??= now;
}
