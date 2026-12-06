using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Criteria.Suggestions;

/// <summary>
/// What the converter sends to the engine (spec 0014, Requirement 2; S7): the position's posting text, and nothing else —
/// no title, unit, hiring manager, criterion, name or id. A prompt input of one <see cref="PromptText"/> (A9).
/// </summary>
public sealed record CriteriaSuggestionInput(PromptText PostingText) : IPromptInput
{
    public static CriteriaSuggestionInput Of(Position position) => new(PromptText.FromPostingText(position.PostingText));

    // Its own text, as every record of the feature (VERIFY round 1, L-1): the posting text's length, never its words.
    public override string ToString() => $"{nameof(CriteriaSuggestionInput)} {{ PostingText = {PostingText} }}";
}

/// <summary>A suggested criterion's type, as the answer names it (<c>required</c>, <c>preferred</c>: spec 0013's strict names).</summary>
public enum SuggestedCriterionType
{
    Required,
    Preferred,
}

/// <summary>
/// The engine's answer, exactly in this shape or not at all (spec 0013's strict reader): a list of suggestions, each with
/// all four fields. Lengths and counts are not part of the shape (the provider's schema mode has no length limits); the
/// domain sets aside what breaks them (spec 0014, AC-3).
/// </summary>
public sealed record CriteriaSuggestionAnswer(IReadOnlyList<CriteriaSuggestionAnswerItem> Suggestions)
{
    /// <summary>The suggestions as the domain reads them, in the engine's order.</summary>
    public IEnumerable<SuggestedCriterion> ToSuggested() =>
        Suggestions.Select(s => new SuggestedCriterion(
            s.Text,
            s.Type == SuggestedCriterionType.Preferred ? CriterionType.Preferred : CriterionType.Required,
            s.VerifiabilityNote,
            s.PostingPassage));

    /// <summary>Engine content: the text form counts the suggestions only.</summary>
    public override string ToString() => $"{nameof(CriteriaSuggestionAnswer)} {{ Count = {Suggestions.Count} }}";
}

/// <summary>One suggestion of the answer.</summary>
public sealed record CriteriaSuggestionAnswerItem(string Text, SuggestedCriterionType Type, string VerifiabilityNote, string PostingPassage)
{
    public override string ToString() => $"{nameof(CriteriaSuggestionAnswerItem)} {{ Type = {Type} }}";
}
