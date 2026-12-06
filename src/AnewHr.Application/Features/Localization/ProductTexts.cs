using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;

namespace AnewHr.Application.Features.Localization;

/// <summary>
/// The server's side of the web app's fallback chain (spec 0006, AC-5; BR-12b): the person's language — a shipped one
/// from the bundled files, an added one from the organization's translations — then the organization's default
/// language the same way, then English. Read once per request; the languages and translations are the current
/// organization's only (tenant filter, A7).
/// </summary>
public sealed class ProductTexts(IBundledTexts bundled, ILanguageRepository languages, ITranslationRepository translations) : IProductTexts
{
    public async Task<Func<string, string>> ForAsync(string tag, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tag);
        IReadOnlyDictionary<string, string> english = bundled.For(LanguageTag.English)
            ?? throw new InvalidOperationException("The shipped English texts are missing.");
        List<IReadOnlyDictionary<string, string>> chain = [await TextsOfAsync(tag, cancellationToken)];
        if (await languages.FindDefaultAsync(cancellationToken) is { } fallback && fallback.Tag != tag)
        {
            chain.Add(await TextsOfAsync(fallback.Tag, cancellationToken));
        }

        chain.Add(english);
        return key =>
        {
            foreach (IReadOnlyDictionary<string, string> texts in chain)
            {
                if (texts.TryGetValue(key, out string? text) && text.Length > 0)
                {
                    return text;
                }
            }

            throw new KeyNotFoundException($"The product text '{key}' has no English text.");
        };
    }

    private async Task<IReadOnlyDictionary<string, string>> TextsOfAsync(string tag, CancellationToken cancellationToken) =>
        bundled.For(tag) ?? await translations.TextsAsync(tag, cancellationToken);
}
