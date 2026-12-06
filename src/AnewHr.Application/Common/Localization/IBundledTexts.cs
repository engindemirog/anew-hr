namespace AnewHr.Application.Common.Localization;

/// <summary>
/// The texts that ship with the product, key → text: English and Turkish, read from the web app's own locale files
/// (spec 0021, plan step 2), so the server writes exactly what the screens show. Added languages are not here: their
/// texts are the organization's translations (spec 0006).
/// </summary>
public interface IBundledTexts
{
    /// <summary>The shipped texts of <paramref name="tag"/> (<c>en</c> or <c>tr</c>); <c>null</c> for any other language.</summary>
    IReadOnlyDictionary<string, string>? For(string tag);
}
