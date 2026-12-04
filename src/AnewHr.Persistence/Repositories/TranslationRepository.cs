using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class TranslationRepository(AnewHrDbContext context) : ITranslationRepository
{
    public async Task<IReadOnlyDictionary<string, string>> TextsAsync(string tag, CancellationToken cancellationToken) =>
        await context.Translations.AsNoTracking().Where(t => t.LanguageTag == tag).ToDictionaryAsync(t => t.Key, t => t.Text, StringComparer.Ordinal, cancellationToken);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> KeysByLanguageAsync(CancellationToken cancellationToken) =>
        (await context.Translations.AsNoTracking().Select(t => new { t.LanguageTag, t.Key }).ToListAsync(cancellationToken))
            .GroupBy(t => t.LanguageTag)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(t => t.Key).ToList());

    public Task<Translation?> FindAsync(string tag, string key, CancellationToken cancellationToken) =>
        context.Translations.SingleOrDefaultAsync(t => t.LanguageTag == tag && t.Key == key, cancellationToken);

    public void Add(Translation translation) => context.Translations.Add(translation);

    public void Remove(Translation translation) => context.Translations.Remove(translation);
}
