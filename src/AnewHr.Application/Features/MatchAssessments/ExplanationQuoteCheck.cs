using System.Globalization;
using System.Text;
using AnewHr.Application.Common.Documents;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// Whether an explanation carries the masked CV's words past the row's accepted passages (spec 0016, AC-7; S2; triage round
/// 1b, M-2-R; a <i>distinctive phrase</i> is a run of five or more consecutive words — triage round 2, Info-2). The matrix
/// shows the CV's own words only inside passages the product found in the CV; an explanation is engine text and may say
/// <i>why</i>, never quote. The rule, applied to every row of an answer:
/// <list type="bullet">
/// <item>both sides are read as <b>words</b> in the comparison form the masking uses (<see cref="CompatibilityFold"/>,
/// fix round 3, L-1): compatibility forms unfolded (ligatures, full-width letters), lower case, the Turkish dotted and
/// dotless i (<c>İ</c>, <c>I</c>, <c>ı</c>, <c>i</c>) folded to one letter, diacritics dropped; then every maximal run of
/// letters, digits and marks is a word, a format character (<c>Cf</c>: soft hyphen, zero-width joiner) inside a word is
/// dropped without splitting it, and anything else (white space, line breaks, punctuation, symbols) only separates words.
/// A word hyphenated across a line end (<c>devel-</c> / <c>oped</c>) stays two words (a documented residual);</item>
/// <item>a <b>quote</b> is any run of <see cref="RunWords"/> consecutive words of the explanation that also stands as
/// consecutive words in the masked CV text (all pages read as one text, so a run across a page break counts) and does
/// <b>not</b> stand inside one of that row's accepted passages. A longer run is caught by its five-word windows; a window
/// inside an accepted passage is the passage's own words, which the row shows anyway; a window spanning two adjacent
/// passages stands inside neither and is a quote (the conservative outcome: a re-ask, never a leak).</item>
/// </list>
/// This fold is wider than <see cref="PassageMatcher"/>'s on purpose: a passage is shown as the CV's own words, so it must
/// be found exactly (NFC, white-space runs as one space — the spec's rule); an explanation must not carry the CV's words
/// in any disguise. They differ only in the safe direction: a passage the matcher drops (one character off) makes its
/// echo in the explanation a quote, so the answer is asked again.
/// An answer with a quote is not an answer (<see cref="MatchAssessmentAnswer.Satisfies"/>): it is asked again within the
/// gateway's three attempts, then <i>Engine unavailable — invalid answer</i>, nothing stored (BR-05). Cost: the CV's
/// windows are hashed once per answer, O(C) for C words of the masked text (at most 100,000 characters, spec 0015); each
/// explanation (at most 500 code points, so at most 250 words) is O(E) lookups; each row's passages (at most three of 500
/// characters) O(P). Pure: no I/O, no clock.
/// </summary>
public sealed class ExplanationQuoteCheck
{
    /// <summary>The shortest run of consecutive words that counts as a quote.</summary>
    public const int RunWords = 5;

    private readonly Dictionary<string, int> _vocabulary;
    private readonly HashSet<Window> _cvWindows;

    private ExplanationQuoteCheck(Dictionary<string, int> vocabulary, HashSet<Window> cvWindows)
    {
        _vocabulary = vocabulary;
        _cvWindows = cvWindows;
    }

    /// <summary>Indexes the masked CV text, its pages read in order as one text.</summary>
    public static ExplanationQuoteCheck Of(IEnumerable<string> cvPages)
    {
        ArgumentNullException.ThrowIfNull(cvPages);
        var vocabulary = new Dictionary<string, int>(StringComparer.Ordinal);
        List<int> ids = [];
        foreach (string page in cvPages)
        {
            foreach (string word in Words(page))
            {
                if (!vocabulary.TryGetValue(word, out int id))
                {
                    id = vocabulary.Count;
                    vocabulary.Add(word, id);
                }

                ids.Add(id);
            }
        }

        var windows = new HashSet<Window>();
        for (int i = 0; i + RunWords <= ids.Count; i++)
        {
            windows.Add(new Window(ids[i], ids[i + 1], ids[i + 2], ids[i + 3], ids[i + 4]));
        }

        return new ExplanationQuoteCheck(vocabulary, windows);
    }

    /// <summary>True when <paramref name="explanation"/> holds a run of five CV words that no passage of <paramref name="acceptedPassages"/> holds.</summary>
    public bool QuotesOutside(string explanation, IEnumerable<string> acceptedPassages)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        ArgumentNullException.ThrowIfNull(acceptedPassages);
        HashSet<Window>? inPassages = null;
        int?[] ids = [.. Words(explanation).Select(w => _vocabulary.TryGetValue(w, out int id) ? id : (int?)null)];
        for (int i = 0; i + RunWords <= ids.Length; i++)
        {
            if (ids[i] is not { } a || ids[i + 1] is not { } b || ids[i + 2] is not { } c || ids[i + 3] is not { } d || ids[i + 4] is not { } e)
            {
                continue;
            }

            var window = new Window(a, b, c, d, e);
            if (!_cvWindows.Contains(window))
            {
                continue;
            }

            inPassages ??= PassageWindows(acceptedPassages);
            if (!inPassages.Contains(window))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The words of <paramref name="text"/> as compared: the text in masking's comparison form
    /// (<see cref="CompatibilityFold"/>: compatibility forms unfolded, lower case, Turkish i letters folded to <c>i</c>,
    /// diacritics dropped), then every maximal run of letters, digits and marks is a word; a format character
    /// (<c>Cf</c>: soft hyphen, zero-width joiner, non-joiner or space) inside a word is dropped and does not split it;
    /// anything else separates words.
    /// </summary>
    public static IReadOnlyList<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> words = [];
        var word = new StringBuilder();
        foreach (Rune rune in CompatibilityFold.Fold(text).Text.EnumerateRunes())
        {
            if (IsWordPart(rune))
            {
                word.Append(rune.ToString());
            }
            else if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format)
            {
                continue;
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    private HashSet<Window> PassageWindows(IEnumerable<string> passages)
    {
        var windows = new HashSet<Window>();
        foreach (string passage in passages)
        {
            int[] ids = [.. Words(passage).Select(w => _vocabulary.TryGetValue(w, out int id) ? id : -1)];
            for (int i = 0; i + RunWords <= ids.Length; i++)
            {
                windows.Add(new Window(ids[i], ids[i + 1], ids[i + 2], ids[i + 3], ids[i + 4]));
            }
        }

        return windows;
    }

    private static bool IsWordPart(Rune rune) =>
        Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Counts only: never a CV word (AC-9).</summary>
    public override string ToString() => $"{nameof(ExplanationQuoteCheck)} {{ Words = {_vocabulary.Count}, Windows = {_cvWindows.Count} }}";

    private readonly record struct Window(int A, int B, int C, int D, int E);
}
