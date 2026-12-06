using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// One key as the key list shows it (spec 0023, User experience): never its hash. Creator and revoker are staff names
/// (Identity's own users); <see cref="LastUsedAt"/> is the key's newest call record, none before the first.
/// </summary>
public sealed record IntegrationKeyRow(
    Guid Id,
    string Name,
    string PublicId,
    bool ReadPositions,
    bool ReadApplications,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt,
    string? RevokedByName,
    DateTimeOffset? LastUsedAt)
{
    public override string ToString() => $"{nameof(IntegrationKeyRow)} {{ Id = {Id} }}";
}

/// <summary>Integration keys of the current organization only (tenant filter, A7).</summary>
public interface IIntegrationKeyRepository
{
    Task<IReadOnlyList<IntegrationKeyRow>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Keys neither revoked nor expired at <paramref name="now"/>.</summary>
    Task<int> CountActiveAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Whether an active key has this name, case ignored (the database's <c>lower</c> on both sides).</summary>
    Task<bool> ActiveNameExistsAsync(string name, DateTimeOffset now, CancellationToken cancellationToken);

    void Add(IntegrationKey key);

    /// <summary>
    /// Revokes the key with one conditional statement (<c>… WHERE revoked_at IS NULL</c>, the tenant filter applied):
    /// <see langword="true"/> when this call revoked it, <see langword="false"/> when it was already revoked, and
    /// <see langword="null"/> when the organization has no such key (another organization's answers the same).
    /// </summary>
    Task<bool?> RevokeAsync(Guid keyId, Guid actorUserId, DateTimeOffset at, CancellationToken cancellationToken);
}
