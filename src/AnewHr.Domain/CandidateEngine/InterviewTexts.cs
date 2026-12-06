namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// The length and line rules of the interview kit's texts (spec 0018, Limits): a question 10–500 and a listen-for line
/// 10–300 characters, a scorecard note at most 1000 (10–1000 for a <i>Met</i> or <i>Not met</i> finding). Lengths are
/// counted in code points after trimming, as the database's <c>char_length</c> counts them (Known traps). A question or
/// listen-for line holds no line break.
/// </summary>
public static class InterviewTexts
{
    public const int QuestionMin = 10;
    public const int QuestionMax = 500;
    public const int ListenForMin = 10;
    public const int ListenForMax = 300;
    public const int NoteMin = 10;
    public const int NoteMax = 1000;

    /// <summary>The length after trimming, in code points.</summary>
    public static int LengthOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Trim().EnumerateRunes().Count();
    }

    private static readonly char[] LineBreaks = ['\n', '\r', (char)0x0085, (char)0x2028, (char)0x2029];

    /// <summary>A line feed, carriage return, next line, line separator or paragraph separator.</summary>
    public static bool HasLineBreak(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.AsSpan().IndexOfAny(LineBreaks) >= 0;
    }

    public static bool IsQuestion(string? text) => text is not null && !HasLineBreak(text) && LengthOf(text) is >= QuestionMin and <= QuestionMax;

    public static bool IsListenFor(string? text) => text is not null && !HasLineBreak(text) && LengthOf(text) is >= ListenForMin and <= ListenForMax;
}
