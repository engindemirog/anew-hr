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
        IQueryable<Position> positions = scope.OnlyHiringManagerUserId is { } userId
            ? context.Positions.AsNoTracking().Where(p => p.HiringManagerUserId == userId)
            : context.Positions.AsNoTracking();
        var found = await (from application in context.Applications.AsNoTracking()
                           join position in positions on application.PositionId equals position.Id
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

        List<MatchCriterion> criteria = await context.Criteria.AsNoTracking()
            .Where(c => c.PositionId == found.PositionId && c.RemovedAt == null)
            .OrderBy(c => c.SortOrder)
            .Select(c => new MatchCriterion(c.Id, c.Text, c.Type, c.VerifiabilityNote))
            .ToListAsync(cancellationToken);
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
}
