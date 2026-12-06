using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>What became of an assessment's evidence (spec 0016, Requirement 6).</summary>
public enum MatchEvidenceState
{
    /// <summary>Stored: the rows are shown.</summary>
    Present,

    /// <summary>The CV it read was replaced: its passages and explanations were deleted with it.</summary>
    CvReplaced,

    /// <summary>The CV it read was removed: its passages and explanations were deleted with it.</summary>
    CvRemoved,

    /// <summary>The candidate's retention end has passed: nothing of the evidence is shown.</summary>
    RetentionEnded,
}

/// <summary>
/// The Criteria match card of one application (spec 0016, Requirements 2, 5–8), masked for every role: the business id
/// and nothing of the candidate's identity; passages come from the masked text only. <see cref="Unavailable"/> is why it
/// cannot be assessed now (none when it can); <see cref="Assessment"/> the newest assessment, if any.
/// </summary>
public sealed record MatchAssessmentView(Guid ApplicationId, string CandidateBusinessId, MatchRefusal? Unavailable, MatchAssessmentDetails? Assessment)
{
    public override string ToString() => $"{nameof(MatchAssessmentView)} {{ ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId}, Assessed = {Assessment is not null} }}";
}

/// <summary>
/// The newest assessment: who asked and when, the model and engine version (and whether that version is earlier than the
/// product's current one), its evidence state, and — only while its evidence is present — the summary and the rows.
/// </summary>
public sealed record MatchAssessmentDetails(
    Guid Id,
    string Model,
    string EngineVersion,
    bool EarlierEngineVersion,
    DateTimeOffset AssessedAt,
    string AssessedBy,
    MatchEvidenceState Evidence,
    MatchSummaryView? Summary,
    IReadOnlyList<MatchRowView> Rows)
{
    public override string ToString() => $"{nameof(MatchAssessmentDetails)} {{ Id = {Id}, Evidence = {Evidence}, Rows = {Rows.Count} }}";
}

/// <summary>
/// "7/9 criteria met — not a single score" (Screen 1): rows met, rows in all, rows uncertain, each counting the human
/// verdict where there is one, and how many of the rows carry a human verdict. No percentage, weight or ranking.
/// </summary>
public sealed record MatchSummaryView(int Met, int Total, int Uncertain, int ByPerson);

/// <summary>
/// One row: the criterion (text and type, in the order read), the verdict shown, whether it is shown uncertain because
/// the engine's passage was not found, the explanation, the accepted passages with their page, and the newest human
/// verdict. The engine's own verdict is stored, never shown when it differs (BR-02).
/// </summary>
public sealed record MatchRowView(
    Guid CriterionId,
    int Place,
    string CriterionText,
    CriterionType CriterionType,
    MatchVerdict Verdict,
    bool PassageNotFound,
    string Explanation,
    IReadOnlyList<MatchPassageView> Passages,
    HumanVerdictView? HumanVerdict)
{
    /// <summary>CV-derived words and a person's note: the text form names the row only (AC-9).</summary>
    public override string ToString() => $"{nameof(MatchRowView)} {{ CriterionId = {CriterionId}, Verdict = {Verdict} }}";
}

/// <summary>A passage exactly as in the masked CV text, with its page (none for a DOCX): the source is "CV, page n" or "CV".</summary>
public sealed record MatchPassageView(string Text, int? Page)
{
    public override string ToString() => $"{nameof(MatchPassageView)} {{ Page = {Page} }}";
}

/// <summary>A person's verdict on a row: verdict, note as written (trimmed), the staff member's name and the time.</summary>
public sealed record HumanVerdictView(MatchVerdict Verdict, string Note, string ActorName, DateTimeOffset At)
{
    public override string ToString() => $"{nameof(HumanVerdictView)} {{ Verdict = {Verdict} }}";
}
