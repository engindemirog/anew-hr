using System.Globalization;
using System.Text;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>
/// Whether an explanation carries the masked CV's words past the row's accepted passages (spec 0016, AC-7; S2; triage round
/// 1b, M-2-R). The matrix shows the CV's own words only inside passages the product found in the CV; an explanation is
/// engine text and may say <i>why</i>, never quote. The rule, applied to every row of an answer:
/// <list type="bullet">
/// <item>both sides are read as <b>words</b>: Unicode NFC, then every maximal run of letters, digits and combining marks is
/// a word; anything else (white space, line breaks, punctuation, symbols) only separates words;</item>
/// <item>words are compared without letter case — invariant lower case, then the Turkish dotted and dotless i (<c>İ</c>,
/// <c>I</c>, <c>ı</c>, <c>i</c>) folded to one letter, so no casing of a Turkish word slips through;</item>
/// <item>a <b>quote</b> is any run of <see cref="RunWords"/> consecutive words of the explanation that also stands as
/// consecutive words in the masked CV text (all pages read as one text) and does <b>not</b> stand inside one of that
/// row's accepted passages. A longer run is caught by its five-word windows; a window inside an accepted passage is the
/// passage's own words, which the row shows anyway.</item>
/// </list>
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
    /// The words of <paramref name="text"/> as compared: NFC, maximal runs of letters, digits and combining marks, invariant
    /// lower case with the Turkish i letters folded to <c>i</c>.
    /// </summary>
    public static IReadOnlyList<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> words = [];
        var word = new StringBuilder();
        foreach (Rune rune in Composed(text).EnumerateRunes())
        {
            if (IsWordPart(rune))
            {
                AppendFolded(word, rune);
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

    private static void AppendFolded(StringBuilder word, Rune rune)
    {
        switch (rune.Value)
        {
            case 0x0130: // İ LATIN CAPITAL LETTER I WITH DOT ABOVE
            case 0x0131: // ı LATIN SMALL LETTER DOTLESS I
                word.Append('i');
                return;
            case 0x0307: // combining dot above, as left by a decomposed or full lower-cased İ: part of the folded i
                if (word.Length > 0 && word[^1] == 'i')
                {
                    return;
                }

                break;
        }

        Span<char> buffer = stackalloc char[2];
        int length = Rune.ToLowerInvariant(rune).EncodeToUtf16(buffer);
        word.Append(buffer[..length]);
    }

    /// <summary>The text in Unicode NFC; text that is not well-formed UTF-16 is compared as it is (as <see cref="PassageMatcher"/>).</summary>
    private static string Composed(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    /// <summary>Counts only: never a CV word (AC-9).</summary>
    public override string ToString() => $"{nameof(ExplanationQuoteCheck)} {{ Words = {_vocabulary.Count}, Windows = {_cvWindows.Count} }}";

    private readonly record struct Window(int A, int B, int C, int D, int E);
}
