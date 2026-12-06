using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>What a comparison column shows of its application's newest assessment (spec 0017, Requirement 4).</summary>
public enum ComparisonColumnState
{
    /// <summary>Assessed and its evidence stored: the summary and the cells are shown.</summary>
    Assessed,

    /// <summary>Never assessed: no cells; the Application screen is where HR assesses.</summary>
    NotAssessed,

    /// <summary>The CV the newest assessment read was replaced: its evidence was deleted, no verdict is shown (BR-02).</summary>
    CvReplaced,

    /// <summary>The CV the newest assessment read was removed: its evidence was deleted, no verdict is shown (BR-02).</summary>
    CvRemoved,

    /// <summary>The candidate's retention end has passed: nothing of an assessment is shown (S3).</summary>
    RetentionEnded,
}

/// <summary>
/// A side-by-side comparison of two to four applications of one position (spec 0017): the position's current criteria as
/// rows (every <i>Must-have</i> before every <i>Nice-to-have</i>, each group in the position's order) and the applications as
/// columns in the order they were added. Masked for every role: business ids only. It holds no score, rank, weight or
/// order member: it is evidence for a person to weigh, never a ranking (BR-01).
/// </summary>
public sealed record ComparisonView(
    Guid PositionId,
    string PositionBusinessId,
    string PositionTitle,
    IReadOnlyList<ComparisonCriterionView> Criteria,
    IReadOnlyList<ComparisonColumnView> Columns)
{
    public override string ToString() => $"{nameof(ComparisonView)} {{ PositionId = {PositionId}, Criteria = {Criteria.Count}, Columns = {Columns.Count} }}";
}

/// <summary>A row of the comparison: the criterion as the position holds it now, and its type.</summary>
public sealed record ComparisonCriterionView(Guid Id, string Text, CriterionType Type)
{
    public override string ToString() => $"{nameof(ComparisonCriterionView)} {{ Id = {Id}, Type = {Type} }}";
}

/// <summary>
/// A column: the application by its candidate's business id, its stage and archive state, what is shown of its newest
/// assessment (<see cref="State"/>), whether that assessment was made with an earlier engine version, spec 0016's summary
/// of the card, and one cell per row the assessment has (a row without a cell is "Not assessed"). Summary and cells only
/// when <see cref="State"/> is <see cref="ComparisonColumnState.Assessed"/>.
/// </summary>
public sealed record ComparisonColumnView(
    Guid ApplicationId,
    string CandidateBusinessId,
    ApplicationStage Stage,
    bool Archived,
    ComparisonColumnState State,
    bool EarlierEngineVersion,
    MatchSummaryView? Summary,
    IReadOnlyList<ComparisonCellView> Cells)
{
    public override string ToString() => $"{nameof(ComparisonColumnView)} {{ ApplicationId = {ApplicationId}, CandidateBusinessId = {CandidateBusinessId}, State = {State} }}";
}

/// <summary>
/// A cell: the effective verdict (the newest human verdict of the row, else the verdict spec 0016 shows for the engine's
/// row), whether it is a person's, and the card's own row as its evidence — passages with their page, explanation, the
/// passage-not-found flag, the shown engine verdict and the human verdict with note, author and time.
/// </summary>
public sealed record ComparisonCellView(Guid CriterionId, MatchVerdict Verdict, bool ByPerson, MatchRowView Evidence)
{
    /// <summary>The evidence holds CV words and a person's note: the text form names the cell only.</summary>
    public override string ToString() => $"{nameof(ComparisonCellView)} {{ CriterionId = {CriterionId}, Verdict = {Verdict}, ByPerson = {ByPerson} }}";
}

/// <summary>The one rule a comparison adds to spec 0016's card (spec 0017, Requirement 3).</summary>
public static class ComparisonCells
{
    /// <summary>The cell of a card's row: a person's newest verdict over the engine's shown verdict, marked as a person's.</summary>
    public static ComparisonCellView Of(MatchRowView row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new ComparisonCellView(row.CriterionId, row.HumanVerdict?.Verdict ?? row.Verdict, row.HumanVerdict is not null, row);
    }
}
