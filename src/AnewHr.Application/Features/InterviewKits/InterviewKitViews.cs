using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// The Interview kit card of one application (spec 0018, Requirements 5–8), masked for every role: the business id and
/// nothing of the candidate's identity. After the retention end it holds nothing but that fact. <see cref="Suggest"/> and
/// <see cref="Run"/> are HR's only (none for the Hiring Manager, who sees no suggestion); <see cref="Criteria"/> lists every
/// criterion of the position in order, with its kit questions and — for HR — the undecided suggestions of the newest answer.
/// </summary>
public sealed record InterviewKitView(
    Guid ApplicationId,
    string CandidateBusinessId,
    bool Archived,
    bool RetentionEnded,
    SuggestState? Suggest,
    KitRunView? Run,
    IReadOnlyList<KitCriterionView> Criteria,
    int KitCount,
    IReadOnlyList<ScorecardSummaryView> Scorecards,
    Guid? MyScorecardId)
{
    public override string ToString() => $"{nameof(InterviewKitView)} {{ ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId}, KitCount = {KitCount} }}";
}

/// <summary>Whether HR may ask for questions now (none when they may), and how many criteria are <i>Uncertain</i> as seen.</summary>
public sealed record SuggestState(KitRefusal? Unavailable, int Uncertain);

/// <summary>
/// The newest answer: model, when and by whom, how many suggestions were kept and set aside (by the rules; as protected),
/// how many are still undecided, and whether it read an assessment earlier than the newest.
/// </summary>
public sealed record KitRunView(
    Guid Id, string Model, DateTimeOffset SuggestedAt, string SuggestedBy, int Kept, int SetAsideByRules, int SetAsideProtected, int Undecided, bool FromEarlierAssessment);

/// <summary>One criterion of the position: text, type, the verdict a person sees on the newest assessment (none without evidence), its kit questions and suggestions.</summary>
public sealed record KitCriterionView(
    Guid CriterionId,
    int Place,
    string Text,
    CriterionType Type,
    MatchVerdict? Verdict,
    IReadOnlyList<KitQuestionView> Questions,
    IReadOnlyList<KitSuggestionView> Suggestions)
{
    public override string ToString() => $"{nameof(KitCriterionView)} {{ CriterionId = {CriterionId}, Questions = {Questions.Count}, Suggestions = {Suggestions.Count} }}";
}

/// <summary>A kit question: the question, the listen-for line (none when a person left it empty), its origin, who added it and when.</summary>
public sealed record KitQuestionView(Guid Id, string Question, string? ListenFor, KitQuestionOrigin Origin, string AddedBy, DateTimeOffset AddedAt)
{
    public override string ToString() => $"{nameof(KitQuestionView)} {{ Id = {Id}, Origin = {Origin} }}";
}

/// <summary>An undecided engine suggestion of the newest answer (HR only).</summary>
public sealed record KitSuggestionView(Guid Id, string Question, string ListenFor)
{
    public override string ToString() => $"{nameof(KitSuggestionView)} {{ Id = {Id} }}";
}

/// <summary>One shown scorecard: author, whether it is the reader's own, the interview date, when submitted, and its findings counted.</summary>
public sealed record ScorecardSummaryView(Guid Id, string Author, bool Mine, DateOnly InterviewDate, DateTimeOffset SubmittedAt, int Met, int NotMet, int StillUnclear, int NotCovered)
{
    public override string ToString() => $"{nameof(ScorecardSummaryView)} {{ Id = {Id} }}";
}

/// <summary>A submitted scorecard, read-only: its blocks in the criteria's order. Masked: the business id only.</summary>
public sealed record ScorecardView(
    Guid Id, Guid ApplicationId, string CandidateBusinessId, string Author, bool Mine, DateOnly InterviewDate, DateTimeOffset SubmittedAt, IReadOnlyList<ScorecardBlockView> Blocks)
{
    public override string ToString() => $"{nameof(ScorecardView)} {{ Id = {Id}, ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId} }}";
}

/// <summary>One criterion of a scorecard: its text and type as now, the finding and the note as written.</summary>
public sealed record ScorecardBlockView(Guid CriterionId, int Place, string CriterionText, CriterionType CriterionType, InterviewFinding Finding, string? Note)
{
    public override string ToString() => $"{nameof(ScorecardBlockView)} {{ CriterionId = {CriterionId}, Finding = {Finding} }}";
}
