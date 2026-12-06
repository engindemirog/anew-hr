using System.Text;
using AnewHr.Application.Common.Documents;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>A passage accepted for a row: its words exactly as they stand in the masked CV text, and its page (none for a DOCX).</summary>
public sealed record AcceptedPassage(string Text, int? Page)
{
    /// <summary>CV-derived words: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(AcceptedPassage)} {{ Page = {Page}, Length = {Text.Length} }}";
}

/// <summary>The passages of one row that were accepted, in the engine's order, and how many were dropped.</summary>
public sealed record PassageCheck(IReadOnlyList<AcceptedPassage> Accepted, int Dropped)
{
    public override string ToString() => $"{nameof(PassageCheck)} {{ Accepted = {Accepted.Count}, Dropped = {Dropped} }}";
}

/// <summary>
/// Which of the engine's passages stand (spec 0016, Clarify, Evidence for every verdict; BR-02, BR-03, BR-05). A passage is
/// accepted only when
/// <list type="bullet">
/// <item>it is 10 to 500 characters long (code points, as the database counts them) <b>after</b> the normalization used
/// to compare it — Unicode NFC, every run of white space as one space, surrounding white space trimmed — never on the
/// engine's raw text, so padding cannot carry a short passage past the lower bound (Known traps);</item>
/// <item>it is found inside <b>one</b> page of the masked CV text, compared exactly — letter case counts, ordinal — except
/// that both sides are in Unicode NFC and every run of white space counts as one space (as spec 0014's posting
/// passages); surrounding white space of the passage is not part of it;</item>
/// <item>fewer than three were accepted before it in the row.</item>
/// </list>
/// Anything else is dropped, counted, never repaired and never shown. An accepted passage is kept as it stands in the CV
/// (the CV's own white space and characters), with the page it was found on — the product works out the source, never the
/// engine. The shown slice is the CV's text spanning the bounded passage: its characters other than white space are
/// exactly the passage's (so at most 500 of them), and it differs only by the CV's own runs of white space, which the card
/// renders collapsed. No further cap is applied, so the shown words stay exactly as in the CV (AC-1). Pure: no I/O, no
/// clock.
/// </summary>
public static class PassageMatcher
{
    public const int MinLength = 10;
    public const int MaxLength = 500;
    public const int MaxPerRow = 3;

    public static PassageCheck Check(IReadOnlyList<string> passages, IReadOnlyList<CvSection> pages, bool pagesNumbered)
    {
        ArgumentNullException.ThrowIfNull(passages);
        ArgumentNullException.ThrowIfNull(pages);
        Indexed[] indexed = [.. pages.Select(p => Indexed.Of(p))];
        List<AcceptedPassage> accepted = [];
        int dropped = 0;
        foreach (string passage in passages)
        {
            AcceptedPassage? found = accepted.Count < MaxPerRow ? Find(passage, indexed, pagesNumbered) : null;
            if (found is null)
            {
                dropped++;
            }
            else
            {
                accepted.Add(found);
            }
        }

        return new PassageCheck(accepted, dropped);
    }

    private static AcceptedPassage? Find(string? passage, Indexed[] pages, bool pagesNumbered)
    {
        if (passage is null)
        {
            return null;
        }

        // The bound is measured on what is compared and shown: the passage in NFC, white-space runs as one space, trimmed.
        string needle = PostingPassage.Normalize(Composed(passage)).Trim(' ');
        if (needle.EnumerateRunes().Count() is < MinLength or > MaxLength)
        {
            return null;
        }

        foreach (Indexed page in pages)
        {
            int at = page.Collapsed.IndexOf(needle, StringComparison.Ordinal);
            if (at >= 0)
            {
                int start = page.Origin[at];
                int end = page.Origin[at + needle.Length - 1] + 1;
                return new AcceptedPassage(page.Composed[start..end], pagesNumbered ? page.Number : null);
            }
        }

        return null;
    }

    /// <summary>The text in Unicode NFC; text that is not well-formed UTF-16 is compared as it is (as spec 0014).</summary>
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

    /// <summary>A page in NFC, its white-space-collapsed form, and where each collapsed character stands in the NFC text.</summary>
    private sealed class Indexed
    {
        private Indexed(int number, string composed, string collapsed, int[] origin)
        {
            Number = number;
            Composed = composed;
            Collapsed = collapsed;
            Origin = origin;
        }

        public int Number { get; }

        public string Composed { get; }

        public string Collapsed { get; }

        public int[] Origin { get; }

        public static Indexed Of(CvSection page)
        {
            string composed = Composed(page.Text);
            var collapsed = new StringBuilder(composed.Length);
            var origin = new List<int>(composed.Length);
            bool inSpace = false;
            for (int i = 0; i < composed.Length; i++)
            {
                if (char.IsWhiteSpace(composed[i]))
                {
                    if (!inSpace)
                    {
                        collapsed.Append(' ');
                        origin.Add(i);
                        inSpace = true;
                    }
                }
                else
                {
                    collapsed.Append(composed[i]);
                    origin.Add(i);
                    inSpace = false;
                }
            }

            return new Indexed(page.Number, composed, collapsed.ToString(), [.. origin]);
        }

        public override string ToString() => $"{nameof(Indexed)} {{ Number = {Number} }}";
    }
}
