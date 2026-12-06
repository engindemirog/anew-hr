using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// What the interview kit sends to the engine (spec 0018, Requirement 1, Clarify, What the engine receives; S2, S7): for
/// each criterion seen as <i>Uncertain</i> its number in the position's list, text, type and verifiability note, its row's
/// explanation and accepted passages; and the language for the questions. Nothing else: no name, contact data, business
/// id, position title, posting text, other rows, the whole CV text, human-verdict notes, kit questions or scorecards.
/// Prompt input parts only (A9); the explanation and passages only from an <see cref="OpenedMatchRow"/>.
/// </summary>
public sealed record InterviewQuestionInput(IReadOnlyList<InterviewCriterionInput> Criteria, PromptText QuestionLanguage) : IPromptInput
{
    public static InterviewQuestionInput Of(IReadOnlyList<OpenedMatchRow> uncertainRows, string questionLanguage)
    {
        ArgumentNullException.ThrowIfNull(uncertainRows);
        return new(
            [.. uncertainRows.Select(r => new InterviewCriterionInput(
                r.Place,
                PromptText.FromCriterionText(r.Criterion.Text),
                r.Criterion.Type,
                PromptText.FromCriterionNote(r.Criterion.Note),
                PromptText.FromMatchExplanation(r),
                PromptText.FromMatchPassages(r)))],
            PromptText.FromLanguageTag(questionLanguage));
    }

    // Counts only: never a criterion, an explanation or a passage (AC-9).
    public override string ToString() => $"{nameof(InterviewQuestionInput)} {{ Criteria = {Criteria.Count} }}";
}

/// <summary>One criterion in the prompt: its number in the position's list, text, type, note, the row's explanation and accepted passages.</summary>
public sealed record InterviewCriterionInput(int Number, PromptText Text, CriterionType Type, PromptText Note, PromptText Explanation, IReadOnlyList<PromptText> Evidence) : IPromptInput
{
    public override string ToString() => $"{nameof(InterviewCriterionInput)} {{ Number = {Number}, Type = {Type}, Evidence = {Evidence.Count} }}";
}

/// <summary>
/// The engine's answer, exactly in this shape or not at all (spec 0013's strict reader): a list of suggestions, none of them
/// null (<see cref="IAnswerCheck{TInput}"/>: anything else is re-asked, then <i>Engine unavailable — invalid answer</i>).
/// Everything else about a suggestion — its criterion, lengths, characters, quotes, repeats, limits, protected words — is
/// decided per suggestion by <see cref="SuggestionFilter"/>, which sets a failing one aside.
/// </summary>
public sealed record InterviewQuestionAnswer(IReadOnlyList<SuggestedQuestion> Suggestions) : IAnswerCheck<InterviewQuestionInput>
{
    public bool Satisfies(InterviewQuestionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Suggestions is not null && Suggestions.All(s => s is { Question: not null, ListenFor: not null });
    }

    /// <summary>Engine content: the text form counts the suggestions only.</summary>
    public override string ToString() => $"{nameof(InterviewQuestionAnswer)} {{ Suggestions = {Suggestions?.Count ?? 0} }}";
}

/// <summary>One suggestion: the criterion's number, the question, and what an answer that settles the criterion would show.</summary>
public sealed record SuggestedQuestion(int CriterionNumber, string Question, string ListenFor)
{
    public override string ToString() => $"{nameof(SuggestedQuestion)} {{ CriterionNumber = {CriterionNumber} }}";
}
