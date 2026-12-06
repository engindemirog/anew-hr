using AnewHr.Domain.Common;

namespace AnewHr.Domain.CandidateEngine;

/// <summary>
/// A person's own verdict on one row of an assessment (spec 0016, Clarify, Human verdict; the domain's <i>Human
/// override</i>; BR-10, BR-01): which assessment and criterion, the verdict (it may equal the engine's, to confirm it), who
/// and when. Kept apart from the engine's row, never changing it; append-only. Its note is in its own row
/// (<see cref="HumanVerdictNote"/>). The newest of a row (highest <see cref="Sequence"/>) is shown.
/// </summary>
public sealed class HumanVerdict : ITenantOwned
{
    private HumanVerdict()
    {
    }

    public HumanVerdict(Guid id, Guid tenantId, Guid assessmentId, Guid criterionId, MatchVerdict verdict, Guid actorUserId, DateTimeOffset at)
    {
        if (!Enum.IsDefined(verdict))
        {
            throw new ArgumentOutOfRangeException(nameof(verdict), "Not a verdict; the validator refuses it first.");
        }

        Id = id;
        TenantId = tenantId;
        AssessmentId = assessmentId;
        CriterionId = criterionId;
        Verdict = verdict;
        ActorUserId = actorUserId;
        At = at.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid AssessmentId { get; private set; }

    public Guid CriterionId { get; private set; }

    public MatchVerdict Verdict { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public long Sequence { get; private set; }

    public override string ToString() => $"{nameof(HumanVerdict)} {{ Id = {Id}, Verdict = {Verdict} }}";
}

/// <summary>
/// The note of a human verdict (spec 0016): user content, kept beside the verdict as spec 0011's rationales, 10 to 1000
/// characters after trimming (code points, as the database counts them), stored trimmed, never in a log line.
/// Anonymizing notes at the retention end is backlog B-107.
/// </summary>
public sealed class HumanVerdictNote : ITenantOwned
{
    public const int MinLength = 10;
    public const int MaxLength = 1000;

    private HumanVerdictNote()
    {
        Note = string.Empty;
    }

    public HumanVerdictNote(Guid verdictId, Guid tenantId, string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        string trimmed = note.Trim();
        if (LengthOf(trimmed) is < MinLength or > MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(note), "A note is 10 to 1000 characters after trimming; the validator refuses it first.");
        }

        VerdictId = verdictId;
        TenantId = tenantId;
        Note = trimmed;
    }

    /// <summary>The length after trimming, in code points.</summary>
    public static int LengthOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Trim().EnumerateRunes().Count();
    }

    public Guid VerdictId { get; private set; }

    public Guid TenantId { get; private set; }

    public string Note { get; private set; }

    public override string ToString() => $"{nameof(HumanVerdictNote)} {{ VerdictId = {VerdictId} }}";
}
