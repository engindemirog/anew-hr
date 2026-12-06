using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// One engine answer of criteria suggestions for a draft position (spec 0014): who asked, when, the model and engine
/// version that answered, the suggestions kept in the engine's order, and how many were set aside. Kept, never changed
/// (BR-10). The newest answer of a position (highest <see cref="Sequence"/>) is its list; the undecided suggestions of
/// older answers are <i>replaced</i>: kept, no longer shown and no longer decidable.
/// </summary>
public sealed class CriteriaSuggestionRun : ITenantOwned
{
    /// <summary>At most 30 suggestions are kept per answer, as a position holds at most 30 criteria (spec 0014, Limits).</summary>
    public const int MaxKept = Position.MaxCriteria;

    public const int ModelMaxLength = 64;
    public const int EngineVersionMaxLength = 128;

    private readonly List<CriterionSuggestion> _suggestions = [];

    private CriteriaSuggestionRun()
    {
        Model = EngineVersion = string.Empty;
    }

    private CriteriaSuggestionRun(Guid id, Guid tenantId, Guid positionId, Guid requestedByUserId, DateTimeOffset requestedAt, string model, string engineVersion)
        : this()
    {
        Id = id;
        TenantId = tenantId;
        PositionId = positionId;
        RequestedByUserId = requestedByUserId;
        RequestedAt = requestedAt;
        Model = model;
        EngineVersion = engineVersion;
    }

    /// <summary>
    /// The answer for <paramref name="position"/> as it will be shown (spec 0014, Clarify, Which suggestions are shown;
    /// AC-3). A suggestion is set aside — counted, never shown and never repaired — when its passage is empty, longer than
    /// 500 characters or not in the posting text (<see cref="PostingPassage"/>); its text is empty, longer than 200
    /// characters or holds a line break; its note is empty or longer than 500 characters; or its text repeats a suggestion
    /// kept earlier in this answer (letter case and surrounding spaces ignored). Lengths are counted in code points, as the
    /// database counts them. The first 30 that pass are kept in the engine's order, the rest set aside. A kept suggestion
    /// is stored exactly as the engine wrote it.
    /// </summary>
    public static CriteriaSuggestionRun FromAnswer(
        Guid id,
        Position position,
        Guid requestedByUserId,
        DateTimeOffset requestedAt,
        string model,
        string engineVersion,
        IEnumerable<SuggestedCriterion> answer,
        Func<Guid> newId)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(newId);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(engineVersion);
        var run = new CriteriaSuggestionRun(id, position.TenantId, position.Id, requestedByUserId, requestedAt, model, engineVersion);
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SuggestedCriterion suggested in answer)
        {
            if (run._suggestions.Count < MaxKept && IsShown(suggested, position.PostingText) && kept.Add(suggested.Text.Trim()))
            {
                run._suggestions.Add(new CriterionSuggestion(newId(), run.TenantId, run.Id, run._suggestions.Count + 1, suggested));
            }
            else
            {
                run.SetAsideCount++;
            }
        }

        return run;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid PositionId { get; private set; }

    public Guid RequestedByUserId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>The model that answered (spec 0013's catalogue shape).</summary>
    public string Model { get; private set; }

    /// <summary>The engine version of the call: product version / instructions version.</summary>
    public string EngineVersion { get; private set; }

    /// <summary>How many suggestions of the answer were set aside.</summary>
    public int SetAsideCount { get; private set; }

    /// <summary>Gives the answers of one position their order (database identity): the highest is the newest.</summary>
    public long Sequence { get; private set; }

    /// <summary>The suggestions kept, in the engine's order.</summary>
    public IReadOnlyList<CriterionSuggestion> Suggestions => [.. _suggestions.OrderBy(s => s.Place)];

    private static bool IsShown(SuggestedCriterion suggested, string postingText) =>
        suggested is { Text: not null, VerifiabilityNote: not null, PostingPassage: not null }
        && !string.IsNullOrWhiteSpace(suggested.Text) && CodePoints(suggested.Text) <= Criterion.TextMaxLength && !HasLineBreak(suggested.Text)
        && !string.IsNullOrWhiteSpace(suggested.VerifiabilityNote) && CodePoints(suggested.VerifiabilityNote) <= Criterion.VerifiabilityNoteMaxLength
        && CodePoints(suggested.PostingPassage) <= PostingPassage.MaxLength && PostingPassage.IsIn(suggested.PostingPassage, postingText)
        && Enum.IsDefined(suggested.Type);

    /// <summary>Characters as PostgreSQL's <c>varchar(n)</c> counts them: code points, not UTF-16 units (Known traps).</summary>
    private static int CodePoints(string text) => text.EnumerateRunes().Count();

    /// <summary>Line breaks of every kind, as spec 0009 refuses them in a criterion's text.</summary>
    private static readonly char[] LineBreaks = [(char)0x0A, (char)0x0D, (char)0x0B, (char)0x0C, (char)0x85, (char)0x2028, (char)0x2029];

    private static bool HasLineBreak(string text) =>
        text.AsSpan().IndexOfAny(LineBreaks) >= 0;

    public override string ToString() => $"{nameof(CriteriaSuggestionRun)} {{ Id = {Id}, Kept = {_suggestions.Count}, SetAside = {SetAsideCount} }}";
}
