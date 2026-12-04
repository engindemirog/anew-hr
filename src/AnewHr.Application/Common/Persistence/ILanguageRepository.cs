using AnewHr.Domain.Localization;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The current organization's languages (tenant filter, A7; spec 0006).</summary>
public interface ILanguageRepository
{
    /// <summary>
    /// Holds the organization's row lock until the transaction ends (the same lock as
    /// <see cref="IAdministratorGuard"/>): making a default and removing a language wait for each other,
    /// so the organization always keeps one default that is not removed (AC-6).
    /// </summary>
    Task LockOrganizationAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>The languages offered now, the built-ins first, then by tag.</summary>
    Task<IReadOnlyList<Language>> ListActiveAsync(CancellationToken cancellationToken);

    /// <summary>The language with this normalized tag, removed or not.</summary>
    Task<Language?> FindAsync(string tag, CancellationToken cancellationToken);

    Task<Language?> FindDefaultAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Whether the language is offered, holding its row <c>FOR SHARE</c> until the transaction ends: a
    /// removal waits for the person's choice, or the choice waits for the removal and then sees it gone
    /// (plan 0006, A-1). Only this organization's row is held (review round 1, L-1).
    /// </summary>
    Task<bool> HoldActiveAsync(Guid tenantId, string tag, CancellationToken cancellationToken);

    void Add(Language language);

    /// <summary>
    /// Everyone in the organization who chose <paramref name="tag"/> gets the default again (AC-8). Runs
    /// after the language row is saved: organization, language, then users (docs/conventions.md).
    /// </summary>
    Task<int> MoveUsersToDefaultAsync(string tag, CancellationToken cancellationToken);
}
