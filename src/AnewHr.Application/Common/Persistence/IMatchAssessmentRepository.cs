using AnewHr.Domain.CandidateEngine;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The newest human verdict of a row, with its note, as stored.</summary>
public sealed record StoredHumanVerdict(Guid CriterionId, MatchVerdict Verdict, string Note, Guid ActorUserId, DateTimeOffset At)
{
    /// <summary>The note is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(StoredHumanVerdict)} {{ CriterionId = {CriterionId}, Verdict = {Verdict} }}";
}

/// <summary>
/// The match matrix's own tables (spec 0016), current organization only (A7): assessments and their rows (append-only),
/// their sealed evidence (deleted with the CV it came from), human verdicts and their notes (append-only), and the
/// "already running" claim. Raw statements write the tenant explicitly (Known traps).
/// </summary>
public interface IMatchAssessmentRepository
{
    /// <summary>
    /// Claims the application for one assessment (<c>INSERT … ON CONFLICT … DO UPDATE … WHERE started_at &lt; stale</c>):
    /// false while another claim younger than <paramref name="staleBefore"/> holds it. An autocommit statement, outside
    /// any transaction, so the engine call that follows holds no lock.
    /// </summary>
    Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken);

    /// <summary>Releases the claim, only if it is still this one.</summary>
    Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken);

    /// <summary>Holds the application's row <c>FOR SHARE</c> until the transaction ends; false when it is not found.</summary>
    Task<bool> HoldApplicationAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>Holds the candidate's current CV row <c>FOR KEY SHARE</c> and answers its id; none when there is no CV.</summary>
    Task<Guid?> HoldCurrentCvAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>Adds an assessment with its rows and its sealed evidence, saved with the unit of work.</summary>
    void Add(MatchAssessment assessment, IReadOnlyList<MatchAssessmentEvidence> evidence);

    /// <summary>The application's newest assessment with its rows; none when it was never assessed.</summary>
    Task<MatchAssessment?> NewestAsync(Guid applicationId, CancellationToken cancellationToken);

    /// <summary>An assessment with its rows, read only.</summary>
    Task<MatchAssessment?> FindAsync(Guid assessmentId, CancellationToken cancellationToken);

    /// <summary>The assessment's sealed evidence still stored: none once its CV was replaced or removed.</summary>
    Task<IReadOnlyList<MatchAssessmentEvidence>> EvidenceAsync(Guid assessmentId, CancellationToken cancellationToken);

    /// <summary>Holds the evidence row of one criterion <c>FOR SHARE</c>; false when it is gone (its CV was replaced or removed).</summary>
    Task<bool> HoldEvidenceAsync(Guid assessmentId, Guid criterionId, CancellationToken cancellationToken);

    /// <summary>The newest human verdict of each row of the assessment that has one.</summary>
    Task<IReadOnlyList<StoredHumanVerdict>> NewestHumanVerdictsAsync(Guid assessmentId, CancellationToken cancellationToken);

    /// <summary>Appends a human verdict and its note, saved with the unit of work.</summary>
    void AddHumanVerdict(HumanVerdict verdict, HumanVerdictNote note);
}
