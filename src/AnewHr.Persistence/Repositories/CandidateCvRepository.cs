using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>Spec 0015's CVs, inside the tenant filter (A7); the one raw statement writes the tenant explicitly.</summary>
internal sealed class CandidateCvRepository(AnewHrDbContext context) : ICandidateCvRepository
{
    public void Add(CandidateCv cv) => context.CandidateCvs.Add(cv);

    public Task<StoredCvSummary?> SummaryAsync(Guid candidateId, CancellationToken cancellationToken) =>
        context.CandidateCvs.AsNoTracking()
            .Where(c => c.CandidateId == candidateId)
            .Select(c => new StoredCvSummary(c.Id, c.Format, c.SizeBytes, c.PageCount, c.TextState, c.Arrival, c.UploadedAt, c.UploadedByUserId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<CandidateCv?> FindAsync(Guid candidateId, Guid cvId, CancellationToken cancellationToken) =>
        context.CandidateCvs.AsNoTracking().SingleOrDefaultAsync(c => c.CandidateId == candidateId && c.Id == cvId, cancellationToken);

    /// <summary>Uncomposed, so the row lock stays on the statement itself (Known traps: raw SQL skips the tenant filter).</summary>
    public async Task<Guid?> LockCurrentAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        List<Guid> ids = await context.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM candidate_cvs WHERE tenant_id = {context.CurrentTenantId} AND candidate_id = {candidateId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return ids.Count == 0 ? null : ids[0];
    }

    public Task DeleteAsync(Guid cvId, CancellationToken cancellationToken) =>
        context.CandidateCvs.Where(c => c.Id == cvId).ExecuteDeleteAsync(cancellationToken);
}
