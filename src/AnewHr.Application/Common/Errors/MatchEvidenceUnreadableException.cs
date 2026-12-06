namespace AnewHr.Application.Common.Errors;

/// <summary>
/// Stored match evidence does not open (spec 0016, AC-9): altered, moved to another row, or sealed under another
/// installation secret key. Answered as an error, never as other words; the message holds no content.
/// </summary>
public sealed class MatchEvidenceUnreadableException() : Exception(Code)
{
    public const string Code = "match.unreadable";
}
