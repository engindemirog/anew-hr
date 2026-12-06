using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.IntegrationKeys;

/// <summary>A key's status in the list (spec 0023, User experience): revoked first, then expired, else active.</summary>
public enum IntegrationKeyStatus
{
    Active,
    Expired,
    Revoked,
}

/// <summary>
/// One key of the list: never the hash or the key text — the public identifier only (AC-1). Creator and revoker are staff
/// names; <see cref="LastUsedAt"/> is none until the first answered call (AC-7).
/// </summary>
public sealed record IntegrationKeyView(
    Guid Id,
    string Name,
    string PublicId,
    IReadOnlyList<IntegrationPermission> Permissions,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    DateTimeOffset ExpiresAt,
    IntegrationKeyStatus Status,
    DateTimeOffset? RevokedAt,
    string? RevokedByName,
    DateTimeOffset? LastUsedAt)
{
    public override string ToString() => $"{nameof(IntegrationKeyView)} {{ Id = {Id}, Status = {Status} }}";
}

/// <summary>The organization's keys — active first, newest first; then the others, newest first — and the active cap.</summary>
public sealed record IntegrationKeysView(IReadOnlyList<IntegrationKeyView> Keys, int MaxActive)
{
    public override string ToString() => $"{nameof(IntegrationKeysView)} {{ Keys = {Keys.Count} }}";
}
