namespace AnewHr.Domain.Recruiting;

/// <summary>Whether the engine can use a CV's text (spec 0015, Requirement 1 and 3).</summary>
public enum CvTextState
{
    /// <summary>At least 50 letters or digits were read: a masked evidence text exists.</summary>
    TextRead,

    /// <summary>Fewer than 50 letters or digits (a scan, an image): the original is kept, no masked evidence text exists.</summary>
    NoTextFound,
}
