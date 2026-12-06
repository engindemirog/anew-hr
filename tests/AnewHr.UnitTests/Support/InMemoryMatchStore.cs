using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// An in-memory stand-in for spec 0016's ports of one application: the subject as the matrix reads it, assessments with
/// their rows and evidence, human verdicts with notes, and the run claim. Additions become visible on save; a rollback
/// drops them. <see cref="Calls"/> shows claims, holds and saves in order.
/// </summary>
public sealed class InMemoryMatchStore : IMatchSubjectReader, IMatchAssessmentRepository, IUnitOfWork
{
    private readonly List<(MatchAssessment Assessment, IReadOnlyList<MatchAssessmentEvidence> Evidence)> _pendingAssessments = [];
    private readonly List<(HumanVerdict Verdict, HumanVerdictNote Note)> _pendingVerdicts = [];
    private int _transactions;
    private long _sequence;

    public MatchSubject? Subject { get; set; }

    /// <summary>Criteria removed from the list since, still found by id.</summary>
    public List<MatchCriterion> RemovedCriteria { get; } = [];

    /// <summary>The row-rule outcome: false makes the subject not found (a position not naming the Hiring Manager).</summary>
    public bool InScope { get; set; } = true;

    public List<(MatchAssessment Assessment, long Sequence)> Assessments { get; } = [];

    public List<MatchAssessmentEvidence> Evidence { get; } = [];

    public List<(HumanVerdict Verdict, HumanVerdictNote Note, long Sequence)> HumanVerdicts { get; } = [];

    public Dictionary<Guid, (Guid ClaimId, DateTimeOffset StartedAt)> Claims { get; } = [];

    public List<string> Calls { get; } = [];

    /// <summary>Runs just before the next transaction's work, as another request committing first would.</summary>
    public Action? BeforeNextTransaction { get; set; }

    /// <summary>Spec 0017: the position as the comparison reads it, and its applications (each with its stage and added time).</summary>
    public MatchPosition? Position { get; set; }

    public List<MatchColumnSubject> Columns { get; } = [];

    /// <summary>Spec 0017: the subject reads of the comparison, in order (position, columns).</summary>
    public List<string> Reads { get; } = [];

    public Task<MatchSubject?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(!InScope ? null : Subject?.ApplicationId == applicationId ? Subject : Columns.Select(c => c.Subject).FirstOrDefault(s => s.ApplicationId == applicationId));

    public Task<MatchPosition?> PositionAsync(Guid positionId, PositionScope scope, CancellationToken cancellationToken)
    {
        Reads.Add("position");
        return Task.FromResult(InScope && Position?.Id == positionId ? Position : null);
    }

    public Task<IReadOnlyList<MatchColumnSubject>> ColumnsAsync(MatchPosition position, IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken)
    {
        Reads.Add("columns");
        return Task.FromResult<IReadOnlyList<MatchColumnSubject>>(
            InScope ? [.. Columns.Where(c => c.Subject.PositionId == position.Id && applicationIds.Contains(c.Subject.ApplicationId))] : []);
    }

    public Task<IReadOnlyDictionary<Guid, MatchCriterion>> CriteriaAsync(IReadOnlyCollection<Guid> criterionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, MatchCriterion>>(
            (Subject?.Criteria ?? []).Concat(Columns.SelectMany(c => c.Subject.Criteria)).Concat(RemovedCriteria).DistinctBy(c => c.Id).Where(c => criterionIds.Contains(c.Id)).ToDictionary(c => c.Id));

    public Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken)
    {
        Calls.Add("claim");
        if (Claims.TryGetValue(applicationId, out var held) && held.StartedAt >= staleBefore)
        {
            return Task.FromResult(false);
        }

        Claims[applicationId] = (claimId, now);
        return Task.FromResult(true);
    }

    public Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken)
    {
        Calls.Add("release");
        if (Claims.TryGetValue(applicationId, out var held) && held.ClaimId == claimId)
        {
            Claims.Remove(applicationId);
        }

        return Task.CompletedTask;
    }

    public Task<bool> HoldApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        Calls.Add("hold-application");
        RequireTransaction();
        return Task.FromResult(Subject?.ApplicationId == applicationId || Columns.Any(c => c.Subject.ApplicationId == applicationId));
    }

    public Task<Guid?> HoldCurrentCvAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        Calls.Add("hold-cv");
        RequireTransaction();
        return Task.FromResult(Subject?.CandidateId == candidateId ? Subject.Cv?.Id : null);
    }

    public void Add(MatchAssessment assessment, IReadOnlyList<MatchAssessmentEvidence> evidence) => _pendingAssessments.Add((assessment, evidence));

    public Task<MatchAssessment?> NewestAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        Reads.Add("newest");
        return Task.FromResult(Assessments.Where(a => a.Assessment.ApplicationId == applicationId).OrderByDescending(a => a.Sequence).Select(a => a.Assessment).FirstOrDefault());
    }

    public Task<MatchAssessment?> FindAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Assessments.Select(a => a.Assessment).SingleOrDefault(a => a.Id == assessmentId));

    public Task<IReadOnlyList<MatchAssessmentEvidence>> EvidenceAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MatchAssessmentEvidence>>([.. Evidence.Where(e => e.AssessmentId == assessmentId)]);

    public Task<bool> HoldEvidenceAsync(Guid assessmentId, Guid criterionId, CancellationToken cancellationToken)
    {
        Calls.Add("hold-evidence");
        RequireTransaction();
        return Task.FromResult(Evidence.Any(e => e.AssessmentId == assessmentId && e.CriterionId == criterionId));
    }

    public Task<IReadOnlyList<StoredHumanVerdict>> NewestHumanVerdictsAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredHumanVerdict>>(
        [
            .. HumanVerdicts.Where(h => h.Verdict.AssessmentId == assessmentId)
                .GroupBy(h => h.Verdict.CriterionId)
                .Select(g => g.OrderByDescending(h => h.Sequence).First())
                .Select(h => new StoredHumanVerdict(h.Verdict.CriterionId, h.Verdict.Verdict, h.Note.Note, h.Verdict.ActorUserId, h.Verdict.At)),
        ]);

    public void AddHumanVerdict(HumanVerdict verdict, HumanVerdictNote note) => _pendingVerdicts.Add((verdict, note));

    /// <summary>Deletes the evidence read from a CV, as the cascade does when that CV is replaced or removed.</summary>
    public void DeleteEvidenceOf(Guid cvId) => Evidence.RemoveAll(e => e.CvId == cvId);

    public bool HasOpenTransaction => _transactions > 0;

    public bool HasPendingChanges => _pendingAssessments.Count + _pendingVerdicts.Count > 0;

    public int Saves { get; private set; }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Action? before = BeforeNextTransaction;
        BeforeNextTransaction = null;
        before?.Invoke();
        _transactions++;
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            _pendingAssessments.Clear();
            _pendingVerdicts.Clear();
            throw;
        }
        finally
        {
            _transactions--;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Calls.Add("save");
        Saves++;
        foreach ((MatchAssessment assessment, IReadOnlyList<MatchAssessmentEvidence> evidence) in _pendingAssessments)
        {
            Assessments.Add((assessment, ++_sequence));
            Evidence.AddRange(evidence);
        }

        foreach ((HumanVerdict verdict, HumanVerdictNote note) in _pendingVerdicts)
        {
            HumanVerdicts.Add((verdict, note, ++_sequence));
        }

        _pendingAssessments.Clear();
        _pendingVerdicts.Clear();
        return Task.CompletedTask;
    }

    private void RequireTransaction()
    {
        if (_transactions == 0)
        {
            throw new InvalidOperationException("A row is held only inside a transaction.");
        }
    }
}
