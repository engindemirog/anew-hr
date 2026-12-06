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
/// <item>an explanation that holds an <b>ambiguous</b> character is refused before any comparison
/// (<see cref="ExplanationFault.AmbiguousCharacter"/>; review round 4, M-1; R-06). Ambiguous: an <b>invisible</b> character
/// (<see cref="IsInvisible"/>: every format character <c>Cf</c> — soft hyphen, zero-width space, joiner and non-joiner,
/// word joiner, <c>U+FEFF</c>, <c>U+180E</c>, bidi controls, tags — and the other default-ignorable code points: the
/// combining grapheme joiner, variation selectors in and outside the BMP, Hangul fillers), looked for after NFC and
/// before the fold, a control character (<see cref="IsRefusedControl"/>: <c>Cc</c> other than tab, line feed and carriage
/// return; review round 5, Info-1), or an unpaired surrogate. An invisible character has no visible meaning — a joiner inside a word or a
/// separator between words — and every interpretation of it either let a disguise through or cost unbounded work, so the
/// product does not interpret it in engine text: it refuses it. A well-behaved engine writes none (the instructions say
/// so), and a refusal costs a re-ask. The explanation then has exactly one reading;</item>
/// <item>both sides are read as <b>words</b> in the comparison form the masking uses (<see cref="CompatibilityFold"/>,
/// fix round 3, L-1): compatibility forms unfolded (ligatures, full-width letters), lower case, the Turkish dotted and
/// dotless i (<c>İ</c>, <c>I</c>, <c>ı</c>, <c>i</c>) folded to one letter, diacritics dropped; every maximal run of
/// letters, digits and marks is a word, and anything visible that is not (white space, line breaks, punctuation,
/// symbols) separates words. A word hyphenated across a line end (<c>devel-</c> / <c>oped</c>) stays two words (a
/// documented residual). The CV and the accepted passages are product-side text and may hold invisible characters: they
/// are indexed in both global readings (every invisible character a joiner; every one a separator);</item>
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
/// An answer with a refused explanation is not an answer (<see cref="MatchAssessmentAnswer.Satisfies"/>): it is asked
/// again within the gateway's three attempts, then <i>Engine unavailable — invalid answer</i>, nothing stored (BR-05).
/// Cost, linear in every case: the CV's five-word windows are hashed once per answer in its two readings, O(C) for C
/// characters of the masked text (at most 100,000, spec 0015) — a word cut by any number of invisible characters is
/// joined with one builder, O(its length) (review round 5, L-1); each explanation (at most 500 code points) is scanned once for an
/// ambiguous character, then its five-word windows — at most 250 — are each one hash lookup; each row's passages (at most
/// three of 500 characters) O(P). No search, no budget. Pure: no I/O, no clock.
/// </summary>
public sealed class ExplanationQuoteCheck
{
    /// <summary>The shortest run of consecutive words that counts as a quote.</summary>
    public const int RunWords = 5;

    /// <summary>What every invisible character of the CV is read as before the fold: one format character, kept by the fold.</summary>
    private const char Marker = '\u200B';

    private const int None = -1;

    private readonly Dictionary<string, int> _vocabulary;
    private readonly HashSet<Window> _cvWindows;

    private ExplanationQuoteCheck(Dictionary<string, int> vocabulary, HashSet<Window> cvWindows)
    {
        _vocabulary = vocabulary;
        _cvWindows = cvWindows;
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
        foreach (List<int> ids in new[] { joined, split })
        {
            AddWindows(windows, ids);
        }

        return new ExplanationQuoteCheck(vocabulary, windows);
    }

    /// <summary>
    /// Why <paramref name="explanation"/> cannot be shown, or <see cref="ExplanationFault.None"/>: it holds an ambiguous
    /// character (refused before any comparison), or a run of five CV words that no passage of
    /// <paramref name="acceptedPassages"/> holds.
    /// </summary>
    public ExplanationFault Check(string explanation, IEnumerable<string> acceptedPassages)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        ArgumentNullException.ThrowIfNull(acceptedPassages);
        if (HoldsAmbiguousCharacter(explanation))
        {
            return ExplanationFault.AmbiguousCharacter;
        }

        // One reading: no invisible character is left to join or separate, so every piece is a word.
        int[] ids = [.. Pieces(explanation).Select(p => _vocabulary.TryGetValue(p.Text, out int id) ? id : None)];
        HashSet<Window>? inPassages = null;
        for (int i = 0; i + RunWords <= ids.Length; i++)
        {
            var window = new Window(ids[i], ids[i + 1], ids[i + 2], ids[i + 3], ids[i + 4]);
            if (_cvWindows.Contains(window))
            {
                inPassages ??= PassageWindows(acceptedPassages);
                if (!inPassages.Contains(window))
                {
                    return ExplanationFault.Quote;
                }
            }
        }

        return ExplanationFault.None;
    }

    /// <summary>
    /// Whether <paramref name="explanation"/> holds a character the check refuses rather than interprets: an unpaired
    /// surrogate (text that is not well-formed has no reading), or, after NFC, an invisible character (<see cref="IsInvisible"/>)
    /// or a control character other than tab, line feed and carriage return (<see cref="IsRefusedControl"/>).
    /// One linear scan.
    /// </summary>
    public static bool HoldsAmbiguousCharacter(string explanation)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        if (HasUnpairedSurrogate(explanation))
        {
            return true;
        }

        foreach (Rune rune in explanation.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (IsInvisible(rune) || IsRefusedControl(rune))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a code point is a control character (<c>Cc</c>) other than tab <c>U+0009</c>, line feed <c>U+000A</c> and
    /// carriage return <c>U+000D</c>: refused in an explanation exactly like an invisible character (review round 5,
    /// Info-1 — the simplest fail-closed rule; how a renderer would show one is not interpreted).
    /// </summary>
    public static bool IsRefusedControl(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control && rune.Value is not (0x09 or 0x0A or 0x0D);

    /// <summary>
    /// The words of <paramref name="text"/> as compared, in the reading that reads every invisible character as a joiner:
    /// the text in masking's comparison form (<see cref="CompatibilityFold"/>: compatibility forms unfolded, lower case,
    /// Turkish i letters folded to <c>i</c>, diacritics dropped), every maximal run of letters, digits and marks a word,
    /// an invisible character (<see cref="IsInvisible"/>) dropped, anything else a separator. The CV is also read with
    /// every invisible character a separator; an explanation holding one is refused (<see cref="Check"/>).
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

    private static bool HasUnpairedSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }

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

    /// <summary>
    /// The pieces joined into words: one builder per word, flushed when a piece does not join it, so a word cut by any
    /// number of invisible characters costs O(its length) (review round 5, L-1: repeated concatenation was quadratic).
    /// </summary>
    private static List<string> Joined(IReadOnlyList<Piece> pieces)
    {
        List<string> words = [];
        var word = new StringBuilder();
        foreach (Piece piece in pieces)
        {
            if (!piece.JoinsPrevious && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }

            word.Append(piece.Text);
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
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

    private static void AddWindows(HashSet<Window> windows, IReadOnlyList<int> ids)
    {
        for (int i = 0; i + RunWords <= ids.Count; i++)
        {
            windows.Add(new Window(ids[i], ids[i + 1], ids[i + 2], ids[i + 3], ids[i + 4]));
        }
    }

    private HashSet<Window> PassageWindows(IEnumerable<string> passages)
    {
        var windows = new HashSet<Window>();
        foreach (string passage in passages)
        {
            IReadOnlyList<Piece> pieces = Pieces(passage);
            foreach (IEnumerable<string> reading in new[] { Joined(pieces), pieces.Select(p => p.Text) })
            {
                AddWindows(windows, [.. reading.Select(w => _vocabulary.TryGetValue(w, out int id) ? id : None)]);
            }
        }

        return windows;
    }

    private static bool IsWordPart(Rune rune) =>
        !IsInvisible(rune) && (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);

    /// <summary>Counts only: never a CV word (AC-9).</summary>
    public override string ToString() => $"{nameof(ExplanationQuoteCheck)} {{ Words = {_vocabulary.Count}, Windows = {_cvWindows.Count} }}";

    private readonly record struct Piece(string Text, bool JoinsPrevious);

    /// <summary>Five word ids in order.</summary>
    private readonly record struct Window(int A, int B, int C, int D, int E);
}

/// <summary>Why an explanation cannot be shown (spec 0016, AC-7): either makes the answer invalid, so it is asked again.</summary>
public enum ExplanationFault
{
    /// <summary>Plain text quoting no CV run outside the row's accepted passages.</summary>
    None,

    /// <summary>An invisible character, a control character or an unpaired surrogate: refused, not interpreted (review round 4, M-1; review round 5, Info-1).</summary>
    AmbiguousCharacter,

    /// <summary>Five consecutive CV words outside every accepted passage of the row.</summary>
    Quote,
}
