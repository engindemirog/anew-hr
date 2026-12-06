using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Criteria.Suggestions;

/// <summary>
/// The posting-to-criteria converter (spec 0014): asking the engine for suggestions on a draft, reading the newest answer,
/// and deciding each suggestion once. Every lookup goes through the position as the person may see it (spec 0008's row
/// rule; another organization's position or suggestion is not found). The engine is called outside any transaction and
/// with nothing unsaved (B-85); its answer is stored afterwards in one short transaction that holds the position's row,
/// so storing, accepting, dismissing and opening the position queue on that one row.
/// </summary>
public sealed class CriteriaSuggestionManagement(
    PositionManagement positions,
    CriteriaManagement criteria,
    ICriteriaSuggestionRepository suggestions,
    ISuggestionDecisionLog decisions,
    IEngineGateway gateway,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>The newest answer of a position the person may see (Requirement 3).</summary>
    public async Task<CriteriaSuggestionsView> ViewAsync(Guid positionId, CancellationToken cancellationToken)
    {
        Position position = await positions.FindAsync(positionId, cancellationToken);
        return await ViewOfAsync(position.Id, cancellationToken);
    }

    /// <summary>
    /// Asks the engine (Requirements 1, 2, 4): refused with its reason on a position that is not a draft, has no posting
    /// text or already has 30 criteria; the engine reads the posting text only; an unavailable engine stores nothing.
    /// </summary>
    public async Task<CriteriaSuggestionsView> SuggestAsync(Guid positionId, CancellationToken cancellationToken)
    {
        Position position = await positions.FindAsync(positionId, cancellationToken);
        if (position.SuggestionRefusal is { } refusal)
        {
            throw new ConflictException(refusal switch
            {
                SuggestionRefusal.NotDraft => ConflictException.PositionNotDraft,
                SuggestionRefusal.PostingEmpty => ConflictException.SuggestionPostingEmpty,
                _ => ConflictException.CriteriaLimit,
            });
        }

        // Leaving the screen cancels the call (the gateway records it as Cancelled).
        EngineResult<CriteriaSuggestionAnswer> result = await gateway.RunAsync(CriteriaSuggestionTasks.SuggestFromPosting, CriteriaSuggestionInput.Of(position), cancellationToken);
        if (result.Unavailable is { } reason)
        {
            throw new EngineUnavailableException(reason);
        }

        // The answer is paid for: once it is in, it is stored even if the person has left meanwhile.
        await unitOfWork.InTransactionAsync(
            async token =>
            {
                PositionStatus status = await suggestions.LockPositionStatusAsync(position.Id, token) ?? throw new NotFoundException();
                if (status != PositionStatus.Draft)
                {
                    throw new ConflictException(ConflictException.PositionNotDraft);
                }

                DateTimeOffset now = clock.GetUtcNow();
                suggestions.Add(CriteriaSuggestionRun.FromAnswer(
                    Guid.CreateVersion7(now), position, positions.ActorId, now, result.Model!, result.EngineVersion!, result.Value!.ToSuggested(), () => Guid.CreateVersion7(now)));
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            CancellationToken.None);
        return await ViewOfAsync(position.Id, CancellationToken.None);
    }

    /// <summary>
    /// Accepts a suggestion as suggested, or as the person edited it (Requirement 5): a criterion under all of spec 0009's
    /// rules, its "added" record, and one decision — <i>accepted with changes</i> only when text, type or note differ after
    /// trimming. The suggestion keeps the engine's words.
    /// </summary>
    public async Task<AcceptedSuggestion> AcceptAsync(Guid positionId, Guid suggestionId, CriterionEdit? edit, uint version, CancellationToken cancellationToken)
    {
        CriterionSuggestion? suggestion = null;
        var details = await criteria.ChangeAsync(
            positionId,
            criterionId: null,
            version,
            (position, now) =>
            {
                CriterionSuggestion accepted = suggestion!;
                (string text, CriterionType type, string note) = edit is { } e ? (e.Text, e.Type, e.Note) : (accepted.Text, accepted.Type, accepted.VerifiabilityNote);
                Guid criterionId = Guid.CreateVersion7(now);
                var change = position.AddCriterion(criterionId, text, type, note, now, accepted.Id);
                decisions.Append(SuggestionDecision.Accept(accepted, positions.ActorId, now, criterionId, edit is not null && accepted.DiffersFrom(text, type, note)));
                return change;
            },
            cancellationToken,
            check: async (position, token) => suggestion = await DecidableAsync(position, suggestionId, token));
        return new AcceptedSuggestion(details, await ViewOfAsync(positionId, cancellationToken));
    }

    /// <summary>Takes a suggestion off the list with no criterion and no rationale; it cannot be undone (Requirement 5).</summary>
    public async Task<CriteriaSuggestionsView> DismissAsync(Guid positionId, Guid suggestionId, CancellationToken cancellationToken)
    {
        await unitOfWork.InTransactionAsync(
            async token =>
            {
                await positions.LockAsync(positionId, token);
                Position position = await positions.FindAsync(positionId, token);
                CriterionSuggestion suggestion = await DecidableAsync(position, suggestionId, token);
                decisions.Append(SuggestionDecision.Dismiss(suggestion, positions.ActorId, clock.GetUtcNow()));
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
        return await ViewOfAsync(positionId, cancellationToken);
    }

    /// <summary>
    /// The suggestion if it may be decided now, with the position's row held: a draft's only (AC-6), of this position
    /// (else not found), not decided yet (AC-5) and of the newest answer (AC-6, else replaced).
    /// </summary>
    private async Task<CriterionSuggestion> DecidableAsync(Position position, Guid suggestionId, CancellationToken cancellationToken)
    {
        if (position.Status != PositionStatus.Draft)
        {
            throw new ConflictException(ConflictException.PositionNotDraft);
        }

        SuggestionState state = await suggestions.FindAsync(position.Id, suggestionId, cancellationToken) ?? throw new NotFoundException();
        if (state.IsDecided)
        {
            throw new ConflictException(ConflictException.SuggestionDecided);
        }

        return state.IsNewest ? state.Suggestion : throw new ConflictException(ConflictException.SuggestionReplaced);
    }

    private async Task<CriteriaSuggestionsView> ViewOfAsync(Guid positionId, CancellationToken cancellationToken)
    {
        CriteriaSuggestionRun? run = await suggestions.NewestAsync(positionId, cancellationToken);
        if (run is null)
        {
            return new CriteriaSuggestionsView(null);
        }

        IReadOnlyDictionary<Guid, SuggestionDecisionKind> decided = await suggestions.DecisionsAsync([.. run.Suggestions.Select(s => s.Id)], cancellationToken);
        int Count(SuggestionDecisionKind kind) => decided.Values.Count(k => k == kind);
        return new CriteriaSuggestionsView(new SuggestionRunView(
            run.Id,
            run.Model,
            run.RequestedAt,
            run.SetAsideCount,
            Count(SuggestionDecisionKind.Accepted),
            Count(SuggestionDecisionKind.AcceptedWithChanges),
            Count(SuggestionDecisionKind.Dismissed),
            [.. run.Suggestions.Where(s => !decided.ContainsKey(s.Id)).Select(s => new SuggestionView(s.Id, s.Text, s.Type, s.VerifiabilityNote, s.PostingPassage))]));
    }
}

/// <summary>A criterion as the person wrote it in "Edit and accept", already checked by spec 0009's field rules.</summary>
public sealed record CriterionEdit(string Text, CriterionType Type, string Note)
{
    public override string ToString() => $"{nameof(CriterionEdit)} {{ Type = {Type} }}";
}
