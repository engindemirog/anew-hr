using System.Text;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Whether a passage an engine suggestion quotes is in the posting text it was read from (spec 0014, Clarify, Which
/// suggestions are shown): compared exactly — letter case counts, ordinal, no culture — except that every run of
/// white space (spaces, tabs, line breaks) counts as one space on both sides, so a passage quoted across a line break
/// still matches. An empty passage, or one of white space only, is in no posting.
/// </summary>
public static class PostingPassage
{
    /// <summary>The longest passage a suggestion may quote, in characters (code points, as the database counts them).</summary>
    public const int MaxLength = 500;

    public static bool IsIn(string? passage, string? postingText)
    {
        if (string.IsNullOrWhiteSpace(passage) || string.IsNullOrEmpty(postingText))
        {
            return false;
        }

        return Normalize(postingText).Contains(Normalize(passage), StringComparison.Ordinal);
    }

    /// <summary>The text with every run of white space replaced by one space; nothing else changes.</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        bool inSpace = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (!inSpace)
                {
                    builder.Append(' ');
                    inSpace = true;
                }
            }
            else
            {
                builder.Append(c);
                inSpace = false;
            }
        }

        return builder.ToString();
    }
}
