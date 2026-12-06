using System.Globalization;
using System.Text;

namespace AnewHr.Application.Common.Documents;

/// <summary>
/// The one comparison form of CV text (spec 0015, Clarify; fix round 1, L-1 of spec 0015; spec 0016, fix round 3, L-1):
/// the masking compares a CV's words with the candidate's data in it, and the match matrix's explanation check compares an
/// engine's explanation with the masked CV in it, so a disguised form of a word cannot pass one comparison and not the
/// other. Compatibility forms unfolded (<c>NormalizationForm.FormKD</c>: ligatures such as <c>ﬁ</c>, full-width letters),
/// Turkish <c>İ</c>, <c>I</c> and <c>ı</c> become <c>i</c>, everything is lower case, and diacritics are dropped
/// (<c>Ş</c> = <c>S</c>, <c>Ğ</c> = <c>G</c>). Format characters (<c>Cf</c>: soft hyphen, zero-width joiner) are kept
/// here, where they stand; a reader of words decides what they mean (Known traps). A default-ignorable non-spacing mark in
/// the BMP (the combining grapheme joiner, the variation selectors <c>U+FE00</c>…<c>U+FE0F</c>) is dropped here like a
/// diacritic; one outside the BMP (the variation selectors <c>U+E0100</c>…) is a surrogate pair and is kept as it is, like
/// every surrogate. So the explanation quote check marks every invisible character before folding, and refuses an
/// explanation holding one (spec 0016, fix rounds 4 and 5). Pure: no I/O.
/// </summary>
public static class CompatibilityFold
{
    /// <summary>
    /// The folded text and, for each folded character <c>i</c>, <c>origin[i]</c>: its index in <paramref name="text"/>; a
    /// combining mark folds to nothing, a ligature to several characters. Text that is not well-formed UTF-16 is folded
    /// character by character all the same (a lone surrogate is kept as it is).
    /// </summary>
    public static (string Text, int[] Origin) Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var folded = new StringBuilder(text.Length);
        var origin = new List<int>(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is 'İ' or 'I' or 'ı')
            {
                folded.Append('i');
                origin.Add(i);
                continue;
            }

            if (char.IsSurrogate(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                if (char.IsSurrogate(c))
                {
                    folded.Append(c);
                    origin.Add(i);
                }

                continue;
            }

            string decomposed = char.ToLowerInvariant(c).ToString().Normalize(NormalizationForm.FormKD);
            foreach (char d in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark)
                {
                    char lower = char.ToLowerInvariant(d);
                    folded.Append(lower is 'ı' or 'İ' ? 'i' : lower);
                    origin.Add(i);
                }
            }
        }

        return (folded.ToString(), [.. origin]);
    }
}
