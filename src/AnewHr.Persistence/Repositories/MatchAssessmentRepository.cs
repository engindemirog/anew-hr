using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0016's tables, inside the tenant filter (A7). Every raw statement writes the tenant explicitly and runs uncomposed
/// (Known traps). The append-only tables are only read and added to; no lock is ever taken on them (Known traps: a lock
/// needs the UPDATE right) — rows are held on the ordinary tables (applications, candidate_cvs, match_assessment_evidence).
/// </summary>
internal sealed class MatchAssessmentRepository(AnewHrDbContext context) : IMatchAssessmentRepository
{
    public async Task<bool> TryClaimAsync(Guid applicationId, Guid claimId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken)
    {
        DateTimeOffset at = now.ToUniversalTime();
        DateTimeOffset stale = staleBefore.ToUniversalTime();
        List<Guid> claimed = await context.Database.SqlQuery<Guid>(
            $"""
            INSERT INTO match_assessment_runs (tenant_id, application_id, claim_id, started_at)
            VALUES ({context.CurrentTenantId}, {applicationId}, {claimId}, {at})
            ON CONFLICT (tenant_id, application_id) DO UPDATE SET claim_id = EXCLUDED.claim_id, started_at = EXCLUDED.started_at
            WHERE match_assessment_runs.started_at < {stale}
            RETURNING claim_id AS "Value"
            """).ToListAsync(cancellationToken);
        return claimed.Count == 1;
    }

    public Task ReleaseAsync(Guid applicationId, Guid claimId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM match_assessment_runs WHERE tenant_id = {context.CurrentTenantId} AND application_id = {applicationId} AND claim_id = {claimId}", cancellationToken);

    public async Task<bool> HoldApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        List<Guid> held = await context.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM applications WHERE id = {applicationId} AND tenant_id = {context.CurrentTenantId} FOR SHARE")
            .ToListAsync(cancellationToken);
        return held.Count == 1;
    }

    public async Task<Guid?> HoldCurrentCvAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        List<Guid> held = await context.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM candidate_cvs WHERE tenant_id = {context.CurrentTenantId} AND candidate_id = {candidateId} FOR KEY SHARE")
            .ToListAsync(cancellationToken);
        return held.Count == 0 ? null : held[0];
    }

    public void Add(MatchAssessment assessment, IReadOnlyList<MatchAssessmentEvidence> evidence)
    {
        context.MatchAssessments.Add(assessment);
        context.MatchAssessmentEvidence.AddRange(evidence);
    }

    public Task<MatchAssessment?> NewestAsync(Guid applicationId, CancellationToken cancellationToken) =>
        context.MatchAssessments.AsNoTracking().Include(a => a.Rows)
            .Where(a => a.ApplicationId == applicationId)
            .OrderByDescending(a => a.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<MatchAssessment?> FindAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        context.MatchAssessments.AsNoTracking().Include(a => a.Rows).SingleOrDefaultAsync(a => a.Id == assessmentId, cancellationToken);

    public async Task<IReadOnlyList<MatchAssessmentEvidence>> EvidenceAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        await context.MatchAssessmentEvidence.AsNoTracking().Where(e => e.AssessmentId == assessmentId).ToListAsync(cancellationToken);

    public async Task<bool> HoldEvidenceAsync(Guid assessmentId, Guid criterionId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        List<Guid> held = await context.Database
            .SqlQuery<Guid>(
                $"SELECT assessment_id AS \"Value\" FROM match_assessment_evidence WHERE tenant_id = {context.CurrentTenantId} AND assessment_id = {assessmentId} AND criterion_id = {criterionId} FOR SHARE")
            .ToListAsync(cancellationToken);
        return held.Count == 1;
    }

    public async Task<IReadOnlyList<StoredHumanVerdict>> NewestHumanVerdictsAsync(Guid assessmentId, CancellationToken cancellationToken)
    {
        var all = await (from verdict in context.HumanVerdicts.AsNoTracking()
                         join note in context.HumanVerdictNotes.AsNoTracking() on verdict.Id equals note.VerdictId
                         where verdict.AssessmentId == assessmentId
                         select new { verdict.CriterionId, verdict.Verdict, note.Note, verdict.ActorUserId, verdict.At, verdict.Sequence })
            .ToListAsync(cancellationToken);
        return [.. all.GroupBy(v => v.CriterionId).Select(g => g.MaxBy(v => v.Sequence)!).Select(v => new StoredHumanVerdict(v.CriterionId, v.Verdict, v.Note, v.ActorUserId, v.At))];
    }

    public void AddHumanVerdict(HumanVerdict verdict, HumanVerdictNote note)
    {
        context.HumanVerdicts.Add(verdict);
        context.HumanVerdictNotes.Add(note);
    }

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A row is held only inside a transaction.");
        }
    }
}
