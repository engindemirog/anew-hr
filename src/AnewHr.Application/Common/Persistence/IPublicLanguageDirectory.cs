using AnewHr.Domain.Localization;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The languages and texts before anyone signs in (spec 0006, AC-2, AC-7): Setup and Sign in show the
/// installation's languages. Not secret: names and product texts, nothing personal.
/// </summary>
public interface IPublicLanguageDirectory
{
    /// <summary>The organization made at setup (one per installation, B-13); none before setup.</summary>
    Task<Guid?> InstallationTenantAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Language>> ListActiveAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<Language?> FindActiveAsync(Guid tenantId, string tag, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, string>> TextsAsync(Guid tenantId, string tag, CancellationToken cancellationToken);
}
