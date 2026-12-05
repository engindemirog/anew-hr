using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// One thing a position asks of a candidate (spec 0009): a one-line text, its type and how it can be
/// verified. It belongs to its <see cref="Position"/> and changes only through it. Text and note are user
/// content: kept as written after trimming, never translated (BR-12c). A removed criterion is kept, not
/// erased, so its change records still point at something (BR-10); it leaves the position's list.
/// </summary>
public sealed class Criterion : ITenantOwned
{
    public const int TextMaxLength = 200;
    public const int VerifiabilityNoteMaxLength = 500;

    private Criterion()
    {
        Text = VerifiabilityNote = string.Empty;
    }

    internal Criterion(Guid id, Guid tenantId, Guid positionId, string text, CriterionType type, string verifiabilityNote, int sortOrder, DateTimeOffset now, Guid? suggestionId = null)
        : this()
    {
        Id = id;
        SuggestionId = suggestionId;
        TenantId = tenantId;
        PositionId = positionId;
        SortOrder = sortOrder;
        CreatedAt = now;
        Set(text, type, verifiabilityNote);
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid PositionId { get; private set; }

    /// <summary>One line, 1–200 characters after trimming.</summary>
    public string Text { get; private set; }

    public CriterionType Type { get; private set; }

    /// <summary>How the criterion can be checked; 1–500 characters after trimming, may span lines.</summary>
    public string VerifiabilityNote { get; private set; }

    /// <summary>The criterion's place in its position's list, from 1, with no gaps among the criteria not removed.</summary>
    public int SortOrder { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// The engine suggestion this criterion was accepted from (spec 0014); none when HR wrote it. It stays when the
    /// criterion is edited later (an ordinary criteria change), so reports can join the two (BR-10).
    /// </summary>
    public Guid? SuggestionId { get; private set; }

    public bool FromSuggestion => SuggestionId is not null;

    /// <summary>When the criterion was removed; none while it is on the list.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    public bool IsRemoved => RemovedAt is not null;

    internal void Set(string text, CriterionType type, string verifiabilityNote)
    {
        Text = text.Trim();
        Type = type;
        VerifiabilityNote = verifiabilityNote.Trim();
    }

    internal void PlaceAt(int sortOrder) => SortOrder = sortOrder;

    internal void Remove(DateTimeOffset now) => RemovedAt = now;
}
