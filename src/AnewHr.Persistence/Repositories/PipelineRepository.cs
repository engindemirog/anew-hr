using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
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

    public async Task<PipelineApplication?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken)
    {
        // The row rule of spec 0008 in the query itself: a Hiring Manager reaches only applications of positions naming them.
        IQueryable<Position> positions = scope.OnlyHiringManagerUserId is { } userId
            ? context.Positions.Where(p => p.HiringManagerUserId == userId)
            : context.Positions;
        var found = await (from application in context.Applications
                           join position in positions on application.PositionId equals position.Id
                           join candidate in context.Candidates on application.CandidateId equals candidate.Id
                           where application.Id == applicationId
                           select new { Application = application, candidate.BusinessId, candidate.RetentionEndsOn, PositionBusinessId = position.BusinessId, position.Title })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : new PipelineApplication(found.Application, found.BusinessId, found.RetentionEndsOn, found.PositionBusinessId, found.Title);
    }

    public uint VersionOf(JobApplication application) => context.Entry(application).Property<uint>(JobApplicationConfiguration.Version).CurrentValue;

    public async Task<IReadOnlyList<PipelineCardView>> ListForPositionAsync(Guid positionId, CancellationToken cancellationToken) =>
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
                   application.ArchiveReason))
            .Take(IPipelineRepository.PipelineLimit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StoredHistoryLine>> ListHistoryAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        List<StoredHistoryLine> added = await context.ApplicationChangeRecords.AsNoTracking()
            .Where(r => r.ApplicationId == applicationId && r.Kind == ApplicationChangeKind.Created)
            .OrderBy(r => r.At).ThenBy(r => r.Id)
            .Select(r => new StoredHistoryLine(r.At, r.ActorUserId, ApplicationHistoryAction.Added, null, r.NewStage, null, null))
            .ToListAsync(cancellationToken);

        // The audit log in the order written (its sequence), each entry with its rationale.
        var entries = await (from entry in context.AuditLogEntries.AsNoTracking()
                             join rationale in context.AuditRationales.AsNoTracking() on entry.Id equals rationale.AuditEntryId
                             where entry.ApplicationId == applicationId
                             orderby entry.Sequence
                             select new { entry.At, entry.ActorUserId, entry.Action, entry.FromStage, entry.ToStage, entry.ArchiveReason, rationale.Text })
            .ToListAsync(cancellationToken);
        return
        [
            .. added,
            .. entries.Select(e => new StoredHistoryLine(e.At, e.ActorUserId, ActionOf(e.Action), e.FromStage, e.ToStage, e.ArchiveReason, e.Text)),
        ];
    }

    private static ApplicationHistoryAction ActionOf(AuditAction action) => action switch
    {
        AuditAction.ApplicationMoved => ApplicationHistoryAction.Moved,
        AuditAction.ApplicationArchived => ApplicationHistoryAction.Archived,
        AuditAction.ApplicationRestored => ApplicationHistoryAction.Restored,
        _ => throw new InvalidOperationException($"{action} is not an application action."),
    };
}
