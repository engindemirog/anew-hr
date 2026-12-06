using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.IntegrationApi;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Spec 0023: the integration API's keyset pages, inside the key's organization (tenant filter, A7). Projections read
/// only what the views hold — never the candidate's name or contact data, the posting text, unit or hiring manager (S2).
/// The retention condition is in the query, so a page is full (plan A-2: as spec 0021's export, from the day after).
/// </summary>
internal sealed class IntegrationReadRepository(AnewHrDbContext context) : IIntegrationReadRepository
{
    public async Task<IReadOnlyList<(IntegrationPositionView View, int Year, int Number)>> PositionsAsync((int Year, int Number)? after, int take, CancellationToken cancellationToken)
    {
        IQueryable<Position> positions = context.Positions.AsNoTracking()
            .Where(p => p.Status == PositionStatus.Open || p.Status == PositionStatus.Closed);
        if (after is { } a)
        {
            positions = positions.Where(p => p.Year > a.Year || (p.Year == a.Year && p.Number > a.Number));
        }

        var rows = await positions
            .OrderBy(p => p.Year).ThenBy(p => p.Number)
            .Take(take)
            .Select(p => new { p.BusinessId, p.Title, p.Status, p.OpenedAt, p.ClosedAt, p.Year, p.Number })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => (new IntegrationPositionView(r.BusinessId, r.Title, r.Status, Day(r.OpenedAt), Day(r.ClosedAt)), r.Year, r.Number))];
    }

    public Task<IntegrationPositionRef?> FindPositionAsync(string businessId, CancellationToken cancellationToken) =>
        context.Positions.AsNoTracking()
            .Where(p => p.BusinessId == businessId && (p.Status == PositionStatus.Open || p.Status == PositionStatus.Closed))
            .Select(p => new IntegrationPositionRef(p.Id, p.BusinessId))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<IntegrationApplicationRow>> ApplicationsAsync(Guid positionId, DateOnly today, (DateTimeOffset AppliedAt, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var query = from application in context.Applications.AsNoTracking()
                    join candidate in context.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
                    where application.PositionId == positionId && candidate.RetentionEndsOn >= today
                    select new { application, candidate.BusinessId };
        if (after is { } a)
        {
            // A row-value comparison, the same order as ORDER BY applied_at, id.
            query = query.Where(x => EF.Functions.GreaterThan(ValueTuple.Create(x.application.AppliedAt, x.application.Id), ValueTuple.Create(a.AppliedAt, a.Id)));
        }

        var rows = await query
            .OrderBy(x => x.application.AppliedAt).ThenBy(x => x.application.Id)
            .Take(take)
            .Select(x => new
            {
                x.application.Id,
                x.BusinessId,
                x.application.Stage,
                x.application.AppliedAt,
                InStageSince = x.application.StageChangedAt ?? x.application.AppliedAt,
                x.application.ArchivedAt,
                x.application.ArchiveReason,
            })
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => new IntegrationApplicationRow(
                new IntegrationApplicationView(
                    r.BusinessId,
                    r.Stage,
                    r.ArchivedAt is null ? IntegrationApplicationStatus.Active : IntegrationApplicationStatus.Archived,
                    r.ArchiveReason,
                    Day(r.AppliedAt),
                    Day(r.InStageSince),
                    Day(r.ArchivedAt)),
                r.AppliedAt,
                r.Id)),
        ];
    }

    /// <summary>The UTC calendar date, as the export writes it.</summary>
    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);

    private static DateOnly? Day(DateTimeOffset? at) => at is { } value ? Day(value) : null;
}
