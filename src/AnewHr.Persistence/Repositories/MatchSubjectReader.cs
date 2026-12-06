using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// The match matrix's projection of an application (spec 0016; A5: read only, nothing tracked). The row rule of spec 0008
/// in the query itself; the candidate's business id and retention end only, never the name or contact data (S2); the CV's
/// id, format and text state only, never its sealed parts.
/// </summary>
internal sealed class MatchSubjectReader(AnewHrDbContext context) : IMatchSubjectReader
{
    public async Task<MatchSubject?> FindAsync(Guid applicationId, PositionScope scope, CancellationToken cancellationToken)
    {
        var found = await (from application in context.Applications.AsNoTracking()
                           join position in Scoped(scope) on application.PositionId equals position.Id
                           join candidate in context.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
                           where application.Id == applicationId
                           select new
                           {
                               application.Id,
                               application.CandidateId,
                               candidate.BusinessId,
                               candidate.RetentionEndsOn,
                               application.ArchivedAt,
                               PositionId = position.Id,
                               position.Status,
                               position.CriteriaRevision,
                           })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        IReadOnlyList<MatchCriterion> criteria = await CurrentCriteriaAsync(found.PositionId, cancellationToken);
        MatchSubjectCv? cv = await context.CandidateCvs.AsNoTracking()
            .Where(c => c.CandidateId == found.CandidateId)
            .Select(c => new MatchSubjectCv(c.Id, c.Format, c.TextState))
            .SingleOrDefaultAsync(cancellationToken);
        return new MatchSubject(
            found.Id, found.CandidateId, found.BusinessId, found.RetentionEndsOn, found.ArchivedAt != null, found.PositionId, found.Status, found.CriteriaRevision, criteria, cv);
    }

    public async Task<IReadOnlyDictionary<Guid, MatchCriterion>> CriteriaAsync(IReadOnlyCollection<Guid> criterionIds, CancellationToken cancellationToken) =>
        await context.Criteria.AsNoTracking()
            .Where(c => criterionIds.Contains(c.Id))
            .Select(c => new MatchCriterion(c.Id, c.Text, c.Type, c.VerifiabilityNote))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

    public async Task<MatchPosition?> PositionAsync(Guid positionId, PositionScope scope, CancellationToken cancellationToken)
    {
        var found = await Scoped(scope).Where(p => p.Id == positionId).Select(p => new { p.Id, p.BusinessId, p.Title }).SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : new MatchPosition(found.Id, found.BusinessId, found.Title, await CurrentCriteriaAsync(found.Id, cancellationToken));
    }

    public async Task<IReadOnlyList<MatchColumnSubject>> ColumnsAsync(MatchPosition position, IReadOnlyCollection<Guid> applicationIds, PositionScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(position);
        Guid positionId = position.Id;

        // One read of the named applications of this position, through the row rule; unknown and foreign ids drop out.
        var found = await (from application in context.Applications.AsNoTracking()
                           join visible in Scoped(scope) on application.PositionId equals visible.Id
                           join candidate in context.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
                           where application.PositionId == positionId && applicationIds.Contains(application.Id)
                           select new
                           {
                               application.Id,
                               application.CandidateId,
                               candidate.BusinessId,
                               candidate.RetentionEndsOn,
                               application.ArchivedAt,
                               application.Stage,
                               application.AppliedAt,
                               visible.Status,
                               visible.CriteriaRevision,
                           })
            .ToListAsync(cancellationToken);
        if (found.Count == 0)
        {
            return [];
        }

        // The position's current criteria as PositionAsync read them: not read a second time (fix round 1, I-2).
        IReadOnlyList<MatchCriterion> criteria = position.Criteria;
        Guid[] candidateIds = [.. found.Select(f => f.CandidateId).Distinct()];
        Dictionary<Guid, MatchSubjectCv> cvs = await context.CandidateCvs.AsNoTracking()
            .Where(c => candidateIds.Contains(c.CandidateId))
            .Select(c => new { c.CandidateId, Cv = new MatchSubjectCv(c.Id, c.Format, c.TextState) })
            .ToDictionaryAsync(c => c.CandidateId, c => c.Cv, cancellationToken);
        return [.. found.Select(f => new MatchColumnSubject(
            new MatchSubject(
                f.Id, f.CandidateId, f.BusinessId, f.RetentionEndsOn, f.ArchivedAt != null, positionId, f.Status, f.CriteriaRevision, criteria, cvs.GetValueOrDefault(f.CandidateId)),
            f.Stage,
            f.AppliedAt))];
    }

    private IQueryable<Position> Scoped(PositionScope scope) => scope.OnlyHiringManagerUserId is { } userId
        ? context.Positions.AsNoTracking().Where(p => p.HiringManagerUserId == userId)
        : context.Positions.AsNoTracking();

    private async Task<IReadOnlyList<MatchCriterion>> CurrentCriteriaAsync(Guid positionId, CancellationToken cancellationToken) =>
        await context.Criteria.AsNoTracking()
            .Where(c => c.PositionId == positionId && c.RemovedAt == null)
            .OrderBy(c => c.SortOrder)
            .Select(c => new MatchCriterion(c.Id, c.Text, c.Type, c.VerifiabilityNote))
            .ToListAsync(cancellationToken);
}
