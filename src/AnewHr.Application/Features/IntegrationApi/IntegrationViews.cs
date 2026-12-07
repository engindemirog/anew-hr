using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.IntegrationApi;

/// <summary>An application's state as the integration API sends it (spec 0023, Clarify; the export's Active / Archived).</summary>
public enum IntegrationApplicationStatus
{
    Active,
    Archived,
}

/// <summary>
/// A position as another system reads it (spec 0023, AC-3): business id, title as written, status (<c>Open</c> /
/// <c>Closed</c>), opened and closed dates (UTC calendar dates). No unit, hiring manager, posting text or criteria: the
/// type holds no member for them. A position closed straight from <i>Draft</i> was never opened (no opened date).
/// </summary>
public sealed record IntegrationPositionView(string BusinessId, string Title, PositionStatus Status, DateOnly? OpenedOn, DateOnly? ClosedOn)
{
    /// <summary>The title is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(IntegrationPositionView)} {{ BusinessId = {BusinessId} }}";
}

/// <summary>
/// An application as another system reads it (spec 0023, AC-4), masked exactly as spec 0021's export (plan A-2): the
/// candidate's business id, stage, Active / Archived, archive reason (none while active), applied, in-stage-since and
/// archived dates. Ids, enums and dates only: no name, contact data, CV, rationale, note, reason text, kit, scorecard
/// or engine output can be carried (MaskedViewTests).
/// </summary>
public sealed record IntegrationApplicationView(
    string CandidateBusinessId,
    ApplicationStage Stage,
    IntegrationApplicationStatus Status,
    ArchiveReason? ArchiveReason,
    DateOnly AppliedOn,
    DateOnly InStageSince,
    DateOnly? ArchivedOn);

/// <summary>One page of a list and the marker of the next page; none on the last page (spec 0023, Clarify, Pages).</summary>
public sealed record IntegrationPage<T>(IReadOnlyList<T> Items, string? Next)
{
    public override string ToString() => $"IntegrationPage {{ Items = {Items.Count} }}";
}

/// <summary>Page size bounds and their refusal codes (spec 0023, AC-3).</summary>
public static class IntegrationPaging
{
    public const int DefaultSize = 50;
    public const int MaxSize = 100;
    public const string PageSizeInvalid = "integration.page-size-invalid";

    /// <summary>
    /// The page size as sent in the address: absent, or 1–100 written as plain digits. Read as text, never bound as a number
    /// by the framework, so a malformed value is answered after the key check like any other input (AC-5).
    /// </summary>
    public static bool TryReadSize(string? text, out int size)
    {
        size = DefaultSize;
        if (text is null)
        {
            return true;
        }

        return text.Length is >= 1 and <= 3 && text.All(char.IsAsciiDigit) && int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out size) && size is >= 1 and <= MaxSize;
    }
}
