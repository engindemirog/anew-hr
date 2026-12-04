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

    private void SetContent(string title, string unit, Guid? hiringManagerUserId, string postingText)
    {
        Title = title.Trim();
        Unit = unit.Trim();
        HiringManagerUserId = hiringManagerUserId;
        PostingText = postingText;
    }
}
