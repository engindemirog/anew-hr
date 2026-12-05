using AnewHr.Domain.Audit;
using AnewHr.Domain.Common;

namespace AnewHr.Domain.Recruiting;

/// <summary>
/// An open job of one organization (spec 0008): HR writes it up as a <see cref="PositionStatus.Draft"/>,
/// opens it, and closes it when hiring is done. Positions are never deleted, so their business ids
/// are never reused. The posting text is user content: kept exactly as written and never translated
/// (BR-12c); title and unit are trimmed.
/// </summary>
public sealed class Position : ITenantOwned
{
    public const int TitleMaxLength = 150;
    public const int UnitMaxLength = 100;
    public const int PostingTextMaxLength = 20_000;

    /// <summary>At most 30 criteria per position (spec 0009, Requirement 3).</summary>
    public const int MaxCriteria = 30;

    /// <summary>Every criterion ever added, removed ones included (they stay for their records); EF maps this field.</summary>
    private readonly List<Criterion> _criteria = [];

    private Position()
    {
        BusinessId = Title = Unit = PostingText = string.Empty;
    }

    private Position(Guid id, Guid tenantId, int year, int number, Guid createdByUserId, DateTimeOffset now)
        : this()
    {
        Id = id;
        TenantId = tenantId;
        Year = year;
        Number = number;
        BusinessId = PositionBusinessId.Format(year, number);
        Status = PositionStatus.Draft;
        CreatedByUserId = createdByUserId;
        CreatedAt = now;
    }

    /// <summary>A new draft with the number the organization's counter gave it for <paramref name="year"/> (AC-1).</summary>
    public static Position Create(Guid id, Guid tenantId, int year, int number, string title, string unit, Guid? hiringManagerUserId, string postingText, Guid createdByUserId, DateTimeOffset now)
    {
        var position = new Position(id, tenantId, year, number, createdByUserId, now);
        position.SetContent(title, unit, hiringManagerUserId, postingText);
        return position;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary><c>POZ-YYYY-NNN</c>, unique in the organization; it never changes (AC-1, AC-2).</summary>
    public string BusinessId { get; private set; }

    /// <summary>The UTC year the position was created in: the year of its business id.</summary>
    public int Year { get; private set; }

    /// <summary>The position's number within its organization and year, from 1.</summary>
    public int Number { get; private set; }

    public string Title { get; private set; }

    /// <summary>Plain text until a Workforce module owns units (backlog B-41).</summary>
    public string Unit { get; private set; }

    /// <summary>
    /// The one Hiring Manager who sees this position, if any (spec 0008, Clarify). It keeps naming a
    /// person who later leaves the role; saving a draft then needs an eligible one or none.
    /// </summary>
    public Guid? HiringManagerUserId { get; private set; }

    public string PostingText { get; private set; }

    public PositionStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    /// <summary>When the position was last opened or reopened: its current opening.</summary>
    public DateTimeOffset? OpenedAt { get; private set; }

    /// <summary>When the position was closed; none while it is not closed.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>A posting text of only spaces and line breaks counts as empty (spec 0008, Clarify).</summary>
    public bool HasPostingText => !string.IsNullOrWhiteSpace(PostingText);

    /// <summary>Only a draft changes; after opening, the posting text is what later steps rest on (BR-02).</summary>
    public bool CanEdit => Status == PositionStatus.Draft;

    public bool CanOpen => Status == PositionStatus.Draft && HasPostingText;

    public bool CanClose => Status is PositionStatus.Draft or PositionStatus.Open;

    public bool CanReopen => Status == PositionStatus.Closed;

    /// <summary>
    /// Why criteria cannot be suggested for this position now, or none (spec 0014, Requirement 1): only a draft, with a
    /// posting text that is not blank, and fewer than <see cref="MaxCriteria"/> criteria (at 30 nothing could be accepted).
    /// </summary>
    public SuggestionRefusal? SuggestionRefusal =>
        Status != PositionStatus.Draft ? Recruiting.SuggestionRefusal.NotDraft
        : !HasPostingText ? Recruiting.SuggestionRefusal.PostingEmpty
        : Criteria.Count >= MaxCriteria ? Recruiting.SuggestionRefusal.Limit
        : null;

    public void Edit(string title, string unit, Guid? hiringManagerUserId, string postingText)
    {
        if (!CanEdit)
        {
            throw new InvalidOperationException("Only a draft position is edited.");
        }

        SetContent(title, unit, hiringManagerUserId, postingText);
    }

    public void Open(DateTimeOffset now)
    {
        if (!CanOpen)
        {
            throw new InvalidOperationException("Only a draft with a posting text opens.");
        }

        Status = PositionStatus.Open;
        OpenedAt = now;
    }

    public void Close(DateTimeOffset now)
    {
        if (!CanClose)
        {
            throw new InvalidOperationException("Only a draft or an open position closes.");
        }

        Status = PositionStatus.Closed;
        ClosedAt = now;
    }

    public void Reopen(DateTimeOffset now)
    {
        if (!CanReopen)
        {
            throw new InvalidOperationException("Only a closed position reopens.");
        }

        Status = PositionStatus.Open;
        OpenedAt = now;
        ClosedAt = null;
    }

    /// <summary>The criteria on the list, in their order; removed ones are not among them (spec 0009).</summary>
    public IReadOnlyList<Criterion> Criteria => [.. _criteria.Where(c => !c.IsRemoved).OrderBy(c => c.SortOrder)];

    /// <summary>
    /// Counts the criteria changes. Each one updates the position's row, so its version moves: the criteria
    /// are part of the position, and a change based on an older view of either is refused (spec 0009, Requirement 6).
    /// </summary>
    public int CriteriaRevision { get; private set; }

    /// <summary>The criterion on this position's list, or none: a removed one, or one of another position (spec 0009, AC-3, AC-7).</summary>
    public Criterion? FindCriterion(Guid criterionId) => _criteria.Find(c => c.Id == criterionId && !c.IsRemoved);

    /// <summary>
    /// A new criterion goes last (spec 0009, Requirement 1); at most <see cref="MaxCriteria"/>, no text twice. One accepted
    /// from an engine suggestion names it (spec 0014) and passes the very same rules.
    /// </summary>
    public CriterionChange AddCriterion(Guid id, string text, CriterionType type, string verifiabilityNote, DateTimeOffset now, Guid? suggestionId = null)
    {
        RequireDraft();
        IReadOnlyList<Criterion> criteria = Criteria;
        if (criteria.Count >= MaxCriteria)
        {
            throw new CriteriaChangeRefusedException(CriteriaRefusal.Limit);
        }

        RequireUniqueText(text, except: null);
        var criterion = new Criterion(id, TenantId, Id, text, type, verifiabilityNote, criteria.Count + 1, now, suggestionId);
        _criteria.Add(criterion);
        CriteriaRevision++;
        return new CriterionChange(id, CriterionChangeKind.Added, null, type, null, criterion.SortOrder);
    }

    public CriterionChange EditCriterion(Guid criterionId, string text, CriterionType type, string verifiabilityNote)
    {
        RequireDraft();
        Criterion criterion = Require(criterionId);
        RequireUniqueText(text, except: criterion);
        CriterionType before = criterion.Type;
        criterion.Set(text, type, verifiabilityNote);
        CriteriaRevision++;
        return new CriterionChange(criterionId, CriterionChangeKind.Edited, before, type, criterion.SortOrder, criterion.SortOrder);
    }

    /// <summary>One place up or down; the first does not move up, the last not down (spec 0009, Requirement 4).</summary>
    public CriterionChange MoveCriterion(Guid criterionId, MoveDirection direction)
    {
        RequireDraft();
        Criterion criterion = Require(criterionId);
        IReadOnlyList<Criterion> criteria = Criteria;
        int index = criterion.SortOrder - 1;
        int target = direction == MoveDirection.Up ? index - 1 : index + 1;
        if (target < 0 || target >= criteria.Count)
        {
            throw new CriteriaChangeRefusedException(CriteriaRefusal.CannotMove);
        }

        int before = criterion.SortOrder;
        Criterion neighbour = criteria[target];
        neighbour.PlaceAt(before);
        criterion.PlaceAt(target + 1);
        CriteriaRevision++;
        return new CriterionChange(criterionId, CriterionChangeKind.Moved, criterion.Type, criterion.Type, before, criterion.SortOrder);
    }

    /// <summary>The criterion leaves the list, kept as removed; the rest close the gap and keep their order (spec 0009, Requirement 4).</summary>
    public CriterionChange RemoveCriterion(Guid criterionId, DateTimeOffset now)
    {
        RequireDraft();
        Criterion criterion = Require(criterionId);
        int before = criterion.SortOrder;
        criterion.Remove(now);
        int place = 1;
        foreach (Criterion rest in Criteria)
        {
            rest.PlaceAt(place++);
        }

        CriteriaRevision++;
        return new CriterionChange(criterionId, CriterionChangeKind.Removed, criterion.Type, null, before, null);
    }

    private void SetContent(string title, string unit, Guid? hiringManagerUserId, string postingText)
    {
        Title = title.Trim();
        Unit = unit.Trim();
        HiringManagerUserId = hiringManagerUserId;
        PostingText = postingText;
    }

    /// <summary>Only a draft's criteria change: once open, later assessments rest on them (spec 0009, Requirement 5).</summary>
    private void RequireDraft()
    {
        if (Status != PositionStatus.Draft)
        {
            throw new CriteriaChangeRefusedException(CriteriaRefusal.NotDraft);
        }
    }

    private Criterion Require(Guid criterionId) => FindCriterion(criterionId) ?? throw new CriteriaChangeRefusedException(CriteriaRefusal.NotFound);

    /// <summary>
    /// No other criterion on the list has the same text, ignoring case and surrounding spaces (spec 0009,
    /// Requirement 2). Ordinal, not culture-aware: the text's language is unknown (plan 0009, Risks).
    /// </summary>
    private void RequireUniqueText(string text, Criterion? except)
    {
        string trimmed = text.Trim();
        if (Criteria.Any(c => c != except && string.Equals(c.Text, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            throw new CriteriaChangeRefusedException(CriteriaRefusal.Duplicate);
        }
    }
}
