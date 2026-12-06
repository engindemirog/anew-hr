using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// What an interview showed about one criterion (spec 0018, Clarify, Interview scorecard): the matrix's three verdicts and
/// <i>Not covered</i>. No numeric score, weight or recommendation. Stored by name.
/// </summary>
public enum InterviewFinding
{
    Met,
    NotMet,
    StillUnclear,
    NotCovered,
}

/// <summary>
/// One person's interview scorecard for an application (spec 0018; BR-01, BR-10): its author, the interview date, when it
/// was submitted and the scorecard of the same author it replaces, if any. Its findings and notes are in their own rows.
/// Append-only: submitting again makes a new scorecard that names the one it replaces (unique), so the shown scorecard of
/// an author is the one nothing replaces. It never changes the matrix, a human verdict or a stage.
/// </summary>
public sealed class InterviewScorecard : ITenantOwned
{
    /// <summary>How far back an interview date may lie (Limits).</summary>
    public const int MaxDaysBack = 90;

    private InterviewScorecard()
    {
    }

    public InterviewScorecard(Guid id, Guid tenantId, Guid applicationId, Guid authorUserId, DateOnly interviewDate, Guid? replacesId, DateTimeOffset at)
    {
        Id = id;
        TenantId = tenantId;
        ApplicationId = applicationId;
        AuthorUserId = authorUserId;
        InterviewDate = interviewDate;
        ReplacesId = replacesId;
        At = at.ToUniversalTime();
    }

    /// <summary>Whether <paramref name="date"/> is an interview date allowed on <paramref name="today"/>: not in the future, at most 90 days back.</summary>
    public static bool IsInterviewDate(DateOnly date, DateOnly today) => date <= today && date >= today.AddDays(-MaxDaysBack);

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ApplicationId { get; private set; }

    public Guid AuthorUserId { get; private set; }

    public DateOnly InterviewDate { get; private set; }

    public Guid? ReplacesId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public long Sequence { get; private set; }

    public override string ToString() => $"{nameof(InterviewScorecard)} {{ Id = {Id}, ApplicationId = {ApplicationId} }}";
}

/// <summary>The finding of one criterion on a scorecard, with the criterion's place in the position's order. Append-only.</summary>
public sealed class ScorecardFinding : ITenantOwned
{
    private ScorecardFinding()
    {
    }

    public ScorecardFinding(Guid scorecardId, Guid tenantId, Guid criterionId, int place, InterviewFinding finding)
    {
        if (!Enum.IsDefined(finding))
        {
            throw new ArgumentOutOfRangeException(nameof(finding));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(place, 1);
        ScorecardId = scorecardId;
        TenantId = tenantId;
        CriterionId = criterionId;
        Place = place;
        Finding = finding;
    }

    /// <summary>A <i>Met</i> or <i>Not met</i> finding needs a note of 10–1000 characters, as a matrix verdict needs its evidence.</summary>
    public static bool NeedsNote(InterviewFinding finding) => finding is InterviewFinding.Met or InterviewFinding.NotMet;

    /// <summary>
    /// Whether <paramref name="note"/> is a note this finding may carry: 10–1000 characters after trimming for a <i>Met</i> or
    /// <i>Not met</i> finding, 1–1000 for the others (code points).
    /// </summary>
    public static bool IsNote(InterviewFinding finding, string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        int length = InterviewTexts.LengthOf(note);
        return length >= (NeedsNote(finding) ? InterviewTexts.NoteMin : 1) && length <= InterviewTexts.NoteMax;
    }

    public Guid ScorecardId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CriterionId { get; private set; }

    public int Place { get; private set; }

    public InterviewFinding Finding { get; private set; }

    public override string ToString() => $"{nameof(ScorecardFinding)} {{ ScorecardId = {ScorecardId}, CriterionId = {CriterionId}, Finding = {Finding} }}";
}

/// <summary>
/// The note of a finding (spec 0018): user content in its own row, as spec 0011's rationales — stored trimmed, 1 to 1000
/// characters (code points), never in a log line. Anonymizing it at the retention end is backlog B-121. Append-only.
/// </summary>
public sealed class ScorecardNote : ITenantOwned
{
    private ScorecardNote()
    {
        Note = string.Empty;
    }

    public ScorecardNote(Guid scorecardId, Guid tenantId, Guid criterionId, string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (InterviewTexts.LengthOf(note) is < 1 or > InterviewTexts.NoteMax)
        {
            throw new ArgumentOutOfRangeException(nameof(note), "A note is 1 to 1000 characters after trimming; the validator refuses it first.");
        }

        ScorecardId = scorecardId;
        TenantId = tenantId;
        CriterionId = criterionId;
        Note = note.Trim();
    }

    public Guid ScorecardId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid CriterionId { get; private set; }

    public string Note { get; private set; }

    public override string ToString() => $"{nameof(ScorecardNote)} {{ ScorecardId = {ScorecardId}, CriterionId = {CriterionId} }}";
}
