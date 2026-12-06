namespace AnewHr.Application.Common.Localization;

/// <summary>
/// Product texts on the server (BR-12a), for what the server itself writes in a person's language — a file (spec 0021).
/// The published port of Localization (A5): other modules ask it, never the language or translation stores.
/// </summary>
public interface IProductTexts
{
    /// <summary>
    /// The texts of <paramref name="tag"/> with the product's fallback chain (BR-12b, spec 0006, AC-5): the language's
    /// own text, else the organization's default language's, else English. A key without an English text is a defect,
    /// never a raw key in the output: the lookup throws (the catalogue test keeps every key in the English file).
    /// </summary>
    Task<Func<string, string>> ForAsync(string tag, CancellationToken cancellationToken);
}
