using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Configurations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// The pipeline's reads and its row lock (spec 0011). Every projection reads only the candidate's business id and
/// retention end, never the name or contact data (S2). The raw lock writes the tenant explicitly (A7; Known traps).
/// </summary>
internal sealed class PipelineRepository(AnewHrDbContext context) : IPipelineRepository
{
    public async Task LockAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("An application is only locked inside the deciding transaction.");
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM applications WHERE id = {applicationId} AND tenant_id = {context.CurrentTenantId} FOR UPDATE", cancellationToken);
    }

    public async Task LockManyAsync(IReadOnlyCollection<Guid> applicationIds, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Applications are only locked inside the deciding transaction.");
        }

        // One statement, rows locked in id order (the LockRows step runs above the sort): every bulk move and every
        // single move takes applications in the same order, so overlapping batches wait instead of deadlocking (AC-6).
        Guid[] ids = [.. applicationIds];
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM applications WHERE id = ANY({ids}) AND tenant_id = {context.CurrentTenantId} ORDER BY id FOR UPDATE", cancellationToken);
    }

    public async Task<PipelineApplication?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken) =>
        (await FindWhereAsync(a => a.Id == applicationId, scope, cancellationToken)).SingleOrDefault();

    public async Task<IReadOnlyList<PipelineApplication>> FindManyAsync(IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken)
    {
        Guid[] ids = [.. applicationIds];
        return await FindWhereAsync(a => ids.Contains(a.Id), scope, cancellationToken);
    }

    private async Task<List<PipelineApplication>> FindWhereAsync(System.Linq.Expressions.Expression<Func<JobApplication, bool>> which, PositionScope scope, CancellationToken cancellationToken)
    {
        // The row rule of spec 0008 in the query itself: a Hiring Manager reaches only applications of positions naming them.
        IQueryable<Position> positions = scope.OnlyHiringManagerUserId is { } userId
            ? context.Positions.Where(p => p.HiringManagerUserId == userId)
            : context.Positions;
        var found = await (from application in context.Applications.Where(which)
                           join position in positions on application.PositionId equals position.Id
                           join candidate in context.Candidates on application.CandidateId equals candidate.Id
                           select new { Application = application, candidate.BusinessId, candidate.RetentionEndsOn, PositionBusinessId = position.BusinessId, position.Title })
            .ToListAsync(cancellationToken);
        return [.. found.Select(f => new PipelineApplication(f.Application, f.BusinessId, f.RetentionEndsOn, f.PositionBusinessId, f.Title))];
    }

    public uint VersionOf(JobApplication application) => context.Entry(application).Property<uint>(JobApplicationConfiguration.Version).CurrentValue;

    public async Task<IReadOnlyList<PipelineCardView>> ListForPositionAsync(Guid positionId, DateOnly today, CancellationToken cancellationToken) =>
        await (from application in context.Applications.AsNoTracking()
               join candidate in context.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
               where application.PositionId == positionId
               orderby application.AppliedAt, application.Id
               select new PipelineCardView(
                   application.Id,
                   candidate.BusinessId,
                   application.Stage,
                   application.Masked,
                   application.AppliedAt,
                   application.StageChangedAt ?? application.AppliedAt,
                   application.ArchivedAt != null,
                   application.ArchivedAt,
                   application.ArchiveReason,
                   EF.Property<uint>(application, JobApplicationConfiguration.Version),
                   candidate.RetentionEndsOn < today))
            .Take(IPipelineRepository.PipelineLimit)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// The "added" record, then the audit log entries in the order written. Each is read by the one class that owns
    /// its table (ApplicationChangeLog, AuditLog), so this repository touches neither record type.
    /// </summary>
    public async Task<IReadOnlyList<StoredHistoryLine>> ListHistoryAsync(Guid applicationId, CancellationToken cancellationToken) =>
    [
        .. await new ApplicationChangeLog(context).AddedAsync(applicationId, cancellationToken),
        .. await new AuditLog(context).HistoryAsync(applicationId, cancellationToken),
    ];

    /// <summary>Spec 0015: the CV row's text state and upload time only; its sealed parts are never read here.</summary>
    public async Task<(CvEvidenceState State, DateTimeOffset? UploadedAt)> EvidenceAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var cv = await context.CandidateCvs.AsNoTracking()
            .Where(c => c.CandidateId == candidateId)
            .Select(c => new { c.TextState, c.UploadedAt })
            .SingleOrDefaultAsync(cancellationToken);
        return cv is null
            ? (CvEvidenceState.None, null)
            : (cv.TextState == CvTextState.TextRead ? CvEvidenceState.TextRead : CvEvidenceState.NoTextFound, cv.UploadedAt);
    }
}
