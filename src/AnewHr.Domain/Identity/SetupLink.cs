using AnewHr.Domain.Common;

namespace AnewHr.Domain.Identity;

/// <summary>
/// A one-time link an Administrator hands to an invited colleague so they set their own password
/// (spec 0005, Requirement 3). Only the token's hash is stored. The persistence layer uses it as one
/// conditional update, so a link is used at most once; this class is the reference model of that rule.
/// </summary>
public sealed class SetupLink : ITenantOwned
{
    /// <summary>A link works for 72 hours from its issue.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);

    private SetupLink()
    {
        TokenHash = string.Empty;
    }

    public SetupLink(Guid id, Guid tenantId, Guid userId, string tokenHash, DateTimeOffset issuedAt)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        TokenHash = tokenHash;
        IssuedAt = issuedAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Set when a newer link is issued for the same user, or the user is deactivated.</summary>
    public DateTimeOffset? ReplacedAt { get; private set; }

    /// <summary>Unused, not replaced, and issued less than 72 hours ago.</summary>
    public bool IsUsableAt(DateTimeOffset now) => UsedAt is null && ReplacedAt is null && now - IssuedAt < Lifetime;

    public bool TryUse(DateTimeOffset now)
    {
        if (!IsUsableAt(now))
        {
            return false;
        }

        UsedAt = now;
        return true;
    }

    public void Replace(DateTimeOffset now)
    {
        if (UsedAt is null)
        {
            ReplacedAt ??= now;
        }
    }
}
