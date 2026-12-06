namespace AnewHr.Application.Common.Errors;

/// <summary>
/// A stored CV does not open (spec 0015, AC-8): altered, moved from another candidate's row, or sealed under another
/// installation secret key. It is answered as an error, never as another person's file; the message holds no content.
/// </summary>
public sealed class CvUnreadableException() : Exception(Code)
{
    public const string Code = "cvs.unreadable";
}
