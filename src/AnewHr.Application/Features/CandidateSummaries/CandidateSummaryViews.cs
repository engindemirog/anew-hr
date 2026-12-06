using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.CandidateSummaries;

/// <summary>Whether the summary is shown, or only its head because the candidate's retention end has passed (spec 0019, States).</summary>
public enum CandidateSummaryState
{
    Shown,

    /// <summary>From the day after the retention end: the head only; no verdict, passage, explanation, question, finding or note.</summary>
    RetentionEnded,
}

/// <summary>What is shown of the newest assessment (spec 0019, States; as spec 0017's column states).</summary>
public enum SummaryEvidenceState
{
    /// <summary>Assessed and its evidence stored: verdicts, passages and explanations are shown.</summary>
    Assessed,

    /// <summary>Never assessed: "Not assessed yet".</summary>
    NotAssessed,

    /// <summary>The CV the newest assessment read was replaced: its evidence was deleted, no verdict is shown (BR-02).</summary>
    CvReplaced,

    /// <summary>The CV the newest assessment read was removed: its evidence was deleted, no verdict is shown (BR-02).</summary>
    CvRemoved,
}

/// <summary>
/// The Candidate summary of one application (spec 0019): composed by fixed rules from what specs 0016 and 0018 store — no
/// engine call, nothing written. Masked for every role: the candidate's business id and nothing of their identity; staff
/// (interviewers, verdict authors) are named. The same answer for HR and the position's Hiring Manager. It holds no score,
/// rank, weight, fit or recommendation member: it is evidence for a person to weigh (BR-01). <see cref="StillOpen"/> and
/// <see cref="FindingsDiffer"/> name criteria in the blocks' order; after the retention end only the head is filled.
/// </summary>
public sealed record CandidateSummaryView(
    Guid ApplicationId,
    string CandidateBusinessId,
    ApplicationStage Stage,
    bool Archived,
    Guid PositionId,
    string PositionBusinessId,
    string PositionTitle,
    PositionStatus PositionStatus,
    DateTimeOffset PreparedAt,
    CandidateSummaryState State,
    SummaryGlanceView? Glance,
    IReadOnlyList<Guid> StillOpen,
    IReadOnlyList<Guid> FindingsDiffer,
    IReadOnlyList<SummaryBlockView> Blocks,
    IReadOnlyList<SummaryInterviewView> Interviews)
{
    public override string ToString() => $"{nameof(CandidateSummaryView)} {{ ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId}, State = {State}, Blocks = {Blocks.Count} }}";
}

/// <summary>
/// At a glance: what is shown of the newest assessment, whether it was made with an earlier engine version, spec 0016's
/// card summary ("7/9 criteria met · 2 uncertain · 1 by a person") while its evidence is stored, how many interviews are
/// recorded (shown scorecards) and the latest interview date. Counts of criteria and of interviews only — never a total,
/// percentage or rate across interviews.
/// </summary>
public sealed record SummaryGlanceView(SummaryEvidenceState Evidence, bool EarlierEngineVersion, MatchSummaryView? Assessment, int Interviews, DateOnly? LatestInterview);

/// <summary>
/// One current criterion: its text and type; its CV evidence as a spec 0017 cell (the effective verdict, whether a person's,
/// and the card's own row) — none when not assessed or the evidence was deleted; whether it is still open and whether its
/// findings differ; the kit's questions for it; and every shown scorecard's finding on it.
/// </summary>
public sealed record SummaryBlockView(
    Guid CriterionId,
    string Text,
    CriterionType Type,
    ComparisonCellView? Evidence,
    bool StillOpen,
    bool FindingsDiffer,
    IReadOnlyList<SummaryQuestionView> Questions,
    IReadOnlyList<SummaryFindingView> Findings)
{
    /// <summary>The evidence, questions and notes are words about a candidate: the text form names the block only.</summary>
    public override string ToString() => $"{nameof(SummaryBlockView)} {{ CriterionId = {CriterionId}, StillOpen = {StillOpen}, FindingsDiffer = {FindingsDiffer} }}";
}

/// <summary>A kit question as a person adopted or wrote it, with its listen-for line (none when left empty).</summary>
public sealed record SummaryQuestionView(Guid Id, string Question, string? ListenFor)
{
    public override string ToString() => $"{nameof(SummaryQuestionView)} {{ Id = {Id} }}";
}

/// <summary>
/// An interviewer's finding on the criterion: the scorecard, the interviewer, the interview date, the finding, the note as
/// written (none without one), and whether the scorecard was submitted before the newest assessment was made.
/// </summary>
public sealed record SummaryFindingView(Guid ScorecardId, string Interviewer, DateOnly InterviewDate, InterviewFinding Finding, string? Note, bool BeforeAssessment)
{
    /// <summary>The note is a person's words about a candidate: never in a log line.</summary>
    public override string ToString() => $"{nameof(SummaryFindingView)} {{ ScorecardId = {ScorecardId}, Finding = {Finding} }}";
}

/// <summary>
/// One shown scorecard (spec 0018's Scorecards line, without the reader-dependent "mine": plan amendment A-4): the
/// interviewer, the interview date, when submitted, its findings counted, and whether it was submitted before the newest
/// assessment was made.
/// </summary>
public sealed record SummaryInterviewView(
    Guid ScorecardId, string Interviewer, DateOnly InterviewDate, DateTimeOffset SubmittedAt, int Met, int NotMet, int StillUnclear, int NotCovered, bool BeforeAssessment)
{
    public override string ToString() => $"{nameof(SummaryInterviewView)} {{ ScorecardId = {ScorecardId} }}";
}
