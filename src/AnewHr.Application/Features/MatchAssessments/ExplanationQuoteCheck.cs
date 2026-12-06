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
/// dotless i (<c>İ</c>, <c>I</c>, <c>ı</c>, <c>i</c>) folded to one letter, diacritics dropped; every maximal run of
/// letters, digits and marks is a word, and anything visible that is not (white space, line breaks, punctuation,
/// symbols) separates words. A word hyphenated across a line end (<c>devel-</c> / <c>oped</c>) stays two words (a
/// documented residual);</item>
/// <item>an <b>invisible</b> character (<see cref="IsInvisible"/>: every format character <c>Cf</c> — soft hyphen,
/// zero-width space, joiner and non-joiner, word joiner, <c>U+FEFF</c>, <c>U+180E</c>, bidi controls, tags — and the other
/// default-ignorable code points: the combining grapheme joiner, variation selectors, Hangul fillers) has no visible
/// meaning, so it is <b>ambiguous</b>: a joiner inside a word or a separator between words (fix round 4, review round 3,
/// L-1; R-06). No single reading is safe — dropping it everywhere joins words a zero-width space separates, splitting
/// on it everywhere splits words a soft hyphen holds together — so the explanation is compared under <b>every</b>
/// reading: each invisible character may join or separate, and a quote is found when any reading yields one. The CV
/// and the accepted passages are indexed in both global readings (every invisible character a joiner; every one a
/// separator);</item>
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
/// windows and their prefixes are hashed once per answer in its two readings, O(C) for C words of the masked text (at
/// most 100,000 characters, spec 0015); each explanation (at most 500 code points) is searched word by word over its
/// readings, every step a hash lookup kept only while it extends a prefix of a CV window, so the states stay bounded by
/// the explanation's length times the CV prefixes it matches; each row's passages (at most three of 500 characters)
/// O(P). Pure: no I/O, no clock.
/// </summary>
public sealed class ExplanationQuoteCheck
{
    /// <summary>The shortest run of consecutive words that counts as a quote.</summary>
    public const int RunWords = 5;

    /// <summary>What every invisible character is read as before the fold: one format character, kept by the fold.</summary>
    private const char Marker = '\u200B';

    private const int None = -1;

    private readonly Dictionary<string, int> _vocabulary;
    private readonly HashSet<Window> _cvWindows;
    private readonly HashSet<Window> _cvPrefixes;
    private readonly int _longestWord;

    private ExplanationQuoteCheck(Dictionary<string, int> vocabulary, HashSet<Window> cvWindows, HashSet<Window> cvPrefixes)
    {
        _vocabulary = vocabulary;
        _cvWindows = cvWindows;
        _cvPrefixes = cvPrefixes;
        _longestWord = vocabulary.Keys.Select(k => k.Length).DefaultIfEmpty(0).Max();
    }

    /// <summary>Indexes the masked CV text, its pages read in order as one text, in both global readings.</summary>
    public static ExplanationQuoteCheck Of(IEnumerable<string> cvPages)
    {
        ArgumentNullException.ThrowIfNull(cvPages);
        var vocabulary = new Dictionary<string, int>(StringComparer.Ordinal);
        List<int> joined = [], split = [];
        foreach (string page in cvPages)
        {
            IReadOnlyList<Piece> pieces = Pieces(page);
            joined.AddRange(Joined(pieces).Select(w => IdOf(vocabulary, w)));
            split.AddRange(pieces.Select(p => IdOf(vocabulary, p.Text)));
        }

        var windows = new HashSet<Window>();
        var prefixes = new HashSet<Window>();
        foreach (List<int> ids in new[] { joined, split })
        {
            for (int i = 0; i < ids.Count; i++)
            {
                Window prefix = Window.Empty;
                for (int k = 0; k < RunWords && i + k < ids.Count; k++)
                {
                    prefix = prefix.With(k, ids[i + k]);
                    (k == RunWords - 1 ? windows : prefixes).Add(prefix);
                }
            }
        }

        return new ExplanationQuoteCheck(vocabulary, windows, prefixes);
    }

    /// <summary>True when <paramref name="explanation"/>, in any of its readings, holds a run of five CV words that no passage of <paramref name="acceptedPassages"/> holds.</summary>
    public bool QuotesOutside(string explanation, IEnumerable<string> acceptedPassages)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        ArgumentNullException.ThrowIfNull(acceptedPassages);
        IReadOnlyList<Piece> pieces = Pieces(explanation);
        HashSet<Window>? inPassages = null;

        // Every reading at once: a state is where the next word starts and the CV-window prefix read so far. A word is one
        // piece or several joined across invisible characters only; it is kept only while it extends a CV prefix.
        var states = new HashSet<(int Next, Window Prefix)>();
        for (int start = 0; start < pieces.Count; start++)
        {
            states.Add((start, Window.Empty));
        }

        for (int k = 0; k < RunWords && states.Count > 0; k++)
        {
            var next = new HashSet<(int Next, Window Prefix)>();
            foreach ((int from, Window prefix) in states)
            {
                var word = new StringBuilder();
                for (int j = from; j < pieces.Count && (j == from || pieces[j].JoinsPrevious); j++)
                {
                    word.Append(pieces[j].Text);
                    if (word.Length > _longestWord)
                    {
                        break;
                    }

                    if (!_vocabulary.TryGetValue(word.ToString(), out int id))
                    {
                        continue;
                    }

                    Window read = prefix.With(k, id);
                    if (k < RunWords - 1)
                    {
                        if (_cvPrefixes.Contains(read))
                        {
                            next.Add((j + 1, read));
                        }
                    }
                    else if (_cvWindows.Contains(read))
                    {
                        inPassages ??= PassageWindows(acceptedPassages);
                        if (!inPassages.Contains(read))
                        {
                            return true;
                        }
                    }
                }
            }

            states = next;
        }

        return false;
    }

    /// <summary>
    /// The words of <paramref name="text"/> as compared, in the reading that reads every invisible character as a joiner:
    /// the text in masking's comparison form (<see cref="CompatibilityFold"/>: compatibility forms unfolded, lower case,
    /// Turkish i letters folded to <c>i</c>, diacritics dropped), every maximal run of letters, digits and marks a word,
    /// an invisible character (<see cref="IsInvisible"/>) dropped, anything else a separator. The check also reads every
    /// invisible character as a separator, and in the explanation each one either way (<see cref="QuotesOutside"/>).
    /// </summary>
    public static IReadOnlyList<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Joined(Pieces(text));
    }

    /// <summary>
    /// Whether a code point has no visible meaning and is therefore ambiguous between a joiner and a separator: every
    /// format character (<c>Cf</c>) and the other Unicode default-ignorable code points (<c>U+034F</c>, Hangul fillers
    /// <c>U+115F</c>, <c>U+1160</c>, <c>U+3164</c>, <c>U+FFA0</c>, <c>U+17B4</c>, <c>U+17B5</c>, Mongolian free variation
    /// selectors <c>U+180B</c>…<c>U+180F</c>, variation selectors, and the reserved default-ignorable ranges).
    /// </summary>
    public static bool IsInvisible(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format || rune.Value is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5
            or (>= 0x180B and <= 0x180F) or 0x2065 or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFFA0 or (>= 0xFFF0 and <= 0xFFF8)
            or (>= 0x1D173 and <= 0x1D17A) or (>= 0xE0000 and <= 0xE0FFF);

    /// <summary>
    /// The text cut at every separator and every invisible character: each piece a run of letters, digits and marks, with
    /// whether only invisible characters stand between it and the piece before (it may join that piece) or a separator
    /// does (it never does). Invisible characters are marked before the fold, so the fold cannot drop some (marks) and
    /// keep others.
    /// </summary>
    private static IReadOnlyList<Piece> Pieces(string text)
    {
        var marked = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length) == System.Buffers.OperationStatus.Done)
            {
                if (IsInvisible(rune))
                {
                    marked.Append(Marker);
                }
                else
                {
                    marked.Append(text, i, length);
                }

                i += length - 1;
            }
            else
            {
                marked.Append(text[i]);
            }
        }

        List<Piece> pieces = [];
        var piece = new StringBuilder();
        bool separated = true;
        foreach (Rune rune in CompatibilityFold.Fold(marked.ToString()).Text.EnumerateRunes())
        {
            if (IsWordPart(rune))
            {
                piece.Append(rune.ToString());
                continue;
            }

            if (piece.Length > 0)
            {
                pieces.Add(new Piece(piece.ToString(), pieces.Count > 0 && !separated));
                piece.Clear();
                separated = false;
            }

            if (rune.Value != Marker && !IsInvisible(rune))
            {
                separated = true;
            }
        }

        if (piece.Length > 0)
        {
            pieces.Add(new Piece(piece.ToString(), pieces.Count > 0 && !separated));
        }

        return pieces;
    }

    private static List<string> Joined(IReadOnlyList<Piece> pieces)
    {
        List<string> words = [];
        foreach (Piece piece in pieces)
        {
            if (piece.JoinsPrevious)
            {
                words[^1] += piece.Text;
            }
            else
            {
                words.Add(piece.Text);
            }
        }

        return words;
    }

    private static int IdOf(Dictionary<string, int> vocabulary, string word)
    {
        if (!vocabulary.TryGetValue(word, out int id))
        {
            id = vocabulary.Count;
            vocabulary.Add(word, id);
        }

        return id;
    }

    private HashSet<Window> PassageWindows(IEnumerable<string> passages)
    {
        var windows = new HashSet<Window>();
        foreach (string passage in passages)
        {
            IReadOnlyList<Piece> pieces = Pieces(passage);
            foreach (IEnumerable<string> reading in new[] { Joined(pieces), pieces.Select(p => p.Text) })
            {
                int[] ids = [.. reading.Select(w => _vocabulary.TryGetValue(w, out int id) ? id : None)];
                for (int i = 0; i + RunWords <= ids.Length; i++)
                {
                    windows.Add(new Window(ids[i], ids[i + 1], ids[i + 2], ids[i + 3], ids[i + 4]));
                }
            }
        }

        return windows;
    }

    private static bool IsWordPart(Rune rune) =>
        !IsInvisible(rune) && (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);

    /// <summary>Counts only: never a CV word (AC-9).</summary>
    public override string ToString() => $"{nameof(ExplanationQuoteCheck)} {{ Words = {_vocabulary.Count}, Windows = {_cvWindows.Count} }}";

    private readonly record struct Piece(string Text, bool JoinsPrevious);

    /// <summary>Five word ids; a prefix of k words holds <see cref="None"/> after them.</summary>
    private readonly record struct Window(int A, int B, int C, int D, int E)
    {
        public static readonly Window Empty = new(None, None, None, None, None);

        public Window With(int index, int id) => index switch
        {
            0 => this with { A = id },
            1 => this with { B = id },
            2 => this with { C = id },
            3 => this with { D = id },
            _ => this with { E = id },
        };
    }
}
