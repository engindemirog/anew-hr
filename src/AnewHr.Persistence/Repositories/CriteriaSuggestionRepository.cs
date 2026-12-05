using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>Spec 0014's suggestions, inside the tenant filter (A7); the one raw statement writes the tenant explicitly.</summary>
internal sealed class CriteriaSuggestionRepository(AnewHrDbContext context) : ICriteriaSuggestionRepository
{
    public void Add(CriteriaSuggestionRun run) => context.CriteriaSuggestionRuns.Add(run);

    /// <summary>Uncomposed, so the row lock stays on the statement itself (Known traps: raw SQL skips the tenant filter).</summary>
    public async Task<PositionStatus?> LockPositionStatusAsync(Guid positionId, CancellationToken cancellationToken)
    {
        List<string> status = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM positions WHERE id = {positionId} AND tenant_id = {context.CurrentTenantId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return status.Count == 0 ? null : Enum.Parse<PositionStatus>(status[0]);
    }

    public Task<CriteriaSuggestionRun?> NewestAsync(Guid positionId, CancellationToken cancellationToken) =>
        context.CriteriaSuggestionRuns.AsNoTracking()
            .Include(r => r.Suggestions)
            .Where(r => r.PositionId == positionId)
            .OrderByDescending(r => r.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, SuggestionDecisionKind>> DecisionsAsync(IReadOnlyCollection<Guid> suggestionIds, CancellationToken cancellationToken) =>
        await context.SuggestionDecisions.AsNoTracking()
            .Where(d => suggestionIds.Contains(d.SuggestionId))
            .ToDictionaryAsync(d => d.SuggestionId, d => d.Kind, cancellationToken);

    public async Task<SuggestionState?> FindAsync(Guid positionId, Guid suggestionId, CancellationToken cancellationToken)
    {
        var found = await context.CriterionSuggestions.AsNoTracking()
            .Where(s => s.Id == suggestionId)
            .Join(context.CriteriaSuggestionRuns.Where(r => r.PositionId == positionId), s => s.RunId, r => r.Id, (s, r) => new
            {
                Suggestion = s,
                IsNewest = !context.CriteriaSuggestionRuns.Any(o => o.PositionId == positionId && o.Sequence > r.Sequence),
                IsDecided = context.SuggestionDecisions.Any(d => d.SuggestionId == s.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : new SuggestionState(found.Suggestion, found.IsNewest, found.IsDecided);
    }
}
