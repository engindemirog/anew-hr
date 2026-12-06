namespace AnewHr.Domain.Recruiting;

/// <summary>
/// Why HR moved an application one stage forward (spec 0020, Clarify, The reason lists): a fixed product list per
/// target stage, stored as its name (data rule 7), shown from resource keys (BR-12a). A reason names the step, never
/// the person. <see cref="Other"/> belongs to every list and needs a note. A step back takes no reason: it needs a
/// written rationale.
/// </summary>
public enum MoveReason
{
    /// <summary>To <i>Interview</i>: meets the must-have criteria.</summary>
    MeetsMustHaves,

    /// <summary>To <i>Interview</i>: points to clarify in an interview.</summary>
    PointsToClarify,

    /// <summary>To <i>Offer</i>: positive interview assessment.</summary>
    InterviewPositive,

    /// <summary>To <i>Offer</i>: references checked.</summary>
    ReferencesChecked,

    /// <summary>To <i>Outcome</i>: offer accepted.</summary>
    OfferAccepted,

    /// <summary>To <i>Outcome</i>: hiring process completed.</summary>
    ProcessCompleted,

    /// <summary>Any target: a reason the list does not name, written in the note (required).</summary>
    Other,
}

/// <summary>The one reason list per target stage (spec 0020, Clarify): a reason of another stage's list is refused.</summary>
public static class MoveReasons
{
    private static readonly IReadOnlyDictionary<ApplicationStage, IReadOnlyList<MoveReason>> Lists = new Dictionary<ApplicationStage, IReadOnlyList<MoveReason>>
    {
        [ApplicationStage.Interview] = [MoveReason.MeetsMustHaves, MoveReason.PointsToClarify, MoveReason.Other],
        [ApplicationStage.Offer] = [MoveReason.InterviewPositive, MoveReason.ReferencesChecked, MoveReason.Other],
        [ApplicationStage.Outcome] = [MoveReason.OfferAccepted, MoveReason.ProcessCompleted, MoveReason.Other],
    };

    /// <summary>The reasons of a forward move into <paramref name="target"/>, in the order shown; none for <i>Screening</i> (nothing moves forward into it).</summary>
    public static IReadOnlyList<MoveReason> For(ApplicationStage target) => Lists.TryGetValue(target, out IReadOnlyList<MoveReason>? reasons) ? reasons : [];

    /// <summary>Whether <paramref name="reason"/> is on <paramref name="target"/>'s list.</summary>
    public static bool Allows(ApplicationStage target, MoveReason reason) => For(target).Contains(reason);
}
