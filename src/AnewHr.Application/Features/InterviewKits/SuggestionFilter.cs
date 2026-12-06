using System.Text;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// A criterion as the filter knows it: its number in the prompt, id, own text (the only text that exempts a protected word,
/// <see cref="ProtectedWords"/>) and its row's accepted passages.
/// </summary>
public sealed record FilterCriterion(int Number, Guid CriterionId, string Text, IReadOnlyList<string> Passages)
{
    public override string ToString() => $"{nameof(FilterCriterion)} {{ Number = {Number}, CriterionId = {CriterionId} }}";
}

/// <summary>A suggestion kept: its criterion, and the question and listen-for line in the form they were measured and are shown.</summary>
public sealed record KeptSuggestion(Guid CriterionId, int CriterionNumber, string Question, string ListenFor)
{
    /// <summary>Engine text that may quote the CV: never in a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(KeptSuggestion)} {{ CriterionId = {CriterionId} }}";
}

/// <summary>The kept suggestions in the engine's order, and how many were set aside, by reason.</summary>
public sealed record FilteredSuggestions(IReadOnlyList<KeptSuggestion> Kept, int SetAsideByRules, int SetAsideProtected)
{
    public override string ToString() => $"{nameof(FilteredSuggestions)} {{ Kept = {Kept.Count}, SetAsideByRules = {SetAsideByRules}, SetAsideProtected = {SetAsideProtected} }}";
}

/// <summary>
/// Which of the engine's suggestions are kept (spec 0018, Clarify, What a suggestion is and Protected characteristics;
/// plan amendment A-4; BR-05). Each suggestion, in the engine's order, is <b>set aside</b> — counted, never shown, never
/// repaired — by the rules when
/// <list type="number">
/// <item>its criterion number was not sent;</item>
/// <item>its question or listen-for line holds an ambiguous character (an invisible character, a control character other
/// than tab, an unpaired surrogate: <see cref="ExplanationQuoteCheck.HoldsAmbiguousCharacter"/>) — refused, not
/// interpreted — or a line break (CR, LF, U+0085, U+2028, U+2029);</item>
/// <item>after normalization (NFC, every run of white space one space, trimmed — the form measured is the form shown,
/// Known traps) its question is not 10–500 or its listen-for line not 10–300 characters (code points);</item>
/// <item>either text repeats five consecutive words of the masked CV that no accepted passage of that criterion's row holds
/// (<see cref="ExplanationQuoteCheck"/>, spec 0016's quote rule reused unchanged);</item>
/// <item>its question repeats a question kept earlier in the answer (compared as words in the shared fold: case and white
/// space ignored);</item>
/// <item>three were already kept for its criterion, or thirty for the answer;</item>
/// </list>
/// and set aside on its own count when either text touches a listed protected characteristic (<see cref="ProtectedWords"/>),
/// checked after the ambiguity rule so no invisible character can split a listed word, and before the limits so it takes
/// no place. Pure: no I/O, no clock.
/// </summary>
public static class SuggestionFilter
{
    public const int MaxPerCriterion = 3;
    public const int MaxPerAnswer = InterviewQuestionRun.MaxSuggestions;

    public static FilteredSuggestions Apply(IReadOnlyList<SuggestedQuestion> suggestions, IReadOnlyList<FilterCriterion> sent, ExplanationQuoteCheck cv, ProtectedWords words)
    {
        ArgumentNullException.ThrowIfNull(suggestions);
        ArgumentNullException.ThrowIfNull(sent);
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(words);
        Dictionary<int, FilterCriterion> byNumber = sent.ToDictionary(c => c.Number);
        List<KeptSuggestion> kept = [];
        var keptQuestions = new HashSet<string>(StringComparer.Ordinal);
        var perCriterion = new Dictionary<int, int>();
        int rules = 0, protectedCount = 0;
        foreach (SuggestedQuestion suggestion in suggestions)
        {
            if (!byNumber.TryGetValue(suggestion.CriterionNumber, out FilterCriterion? criterion)
                || !IsPlain(suggestion.Question) || !IsPlain(suggestion.ListenFor))
            {
                rules++;
                continue;
            }

            string question = Normalized(suggestion.Question);
            string listenFor = Normalized(suggestion.ListenFor);
            if (Length(question) is < InterviewTexts.QuestionMin or > InterviewTexts.QuestionMax
                || Length(listenFor) is < InterviewTexts.ListenForMin or > InterviewTexts.ListenForMax
                || cv.Check(question, criterion.Passages) != ExplanationFault.None
                || cv.Check(listenFor, criterion.Passages) != ExplanationFault.None)
            {
                rules++;
                continue;
            }

            if (words.Touches(question, criterion.Text) || words.Touches(listenFor, criterion.Text))
            {
                protectedCount++;
                continue;
            }

            string key = string.Join(' ', ExplanationQuoteCheck.Words(question));
            int already = perCriterion.GetValueOrDefault(criterion.Number);
            if (keptQuestions.Contains(key) || already >= MaxPerCriterion || kept.Count >= MaxPerAnswer)
            {
                rules++;
                continue;
            }

            keptQuestions.Add(key);
            perCriterion[criterion.Number] = already + 1;
            kept.Add(new KeptSuggestion(criterion.CriterionId, criterion.Number, question, listenFor));
        }

        return new FilteredSuggestions(kept, rules, protectedCount);
    }

    /// <summary>The comparison and display form: NFC, every run of white space one space, trimmed.</summary>
    public static string Normalized(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>Well-formed, no invisible or control character, no line break: one reading only.</summary>
    private static bool IsPlain(string text) =>
        text is not null && !ExplanationQuoteCheck.HoldsAmbiguousCharacter(text) && !InterviewTexts.HasLineBreak(text);

    private static int Length(string text) => text.EnumerateRunes().Count();
}
