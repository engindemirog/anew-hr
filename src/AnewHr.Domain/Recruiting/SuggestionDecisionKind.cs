namespace AnewHr.Domain.Recruiting;

/// <summary>What a human made of an engine suggestion (spec 0014, BR-10). Stored by name.</summary>
public enum SuggestionDecisionKind
{
    /// <summary>Added as a criterion as suggested (or edited back to the same text, type and note).</summary>
    Accepted,

    /// <summary>Added as a criterion with a text, type or note that differs from the suggestion after trimming.</summary>
    AcceptedWithChanges,

    /// <summary>Taken off the list; no criterion was added.</summary>
    Dismissed,
}

/// <summary>Why criteria suggestions cannot be asked for (spec 0014, Requirement 1).</summary>
public enum SuggestionRefusal
{
    NotDraft,
    PostingEmpty,
    Limit,
}
