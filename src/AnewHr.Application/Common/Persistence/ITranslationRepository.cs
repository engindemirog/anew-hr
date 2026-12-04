using AnewHr.Domain.Localization;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The current organization's translations (tenant filter, A7; spec 0006).</summary>
public interface ITranslationRepository
{
    /// <summary>Key → text of one language.</summary>
    Task<IReadOnlyDictionary<string, string>> TextsAsync(string tag, CancellationToken cancellationToken);

    /// <summary>The translated keys of every language, by tag.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> KeysByLanguageAsync(CancellationToken cancellationToken);

    Task<Translation?> FindAsync(string tag, string key, CancellationToken cancellationToken);

    void Add(Translation translation);

    void Remove(Translation translation);
}
