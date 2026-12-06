using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;

namespace AnewHr.Application.Features.InterviewKits;

/// <summary>
/// Which rows of the newest match assessment get engine questions (spec 0018, Clarify, Which criteria get questions;
/// BR-03): those a person sees as <i>Uncertain</i> — the newest human verdict where there is one, else the shown verdict
/// (which is <i>Uncertain</i> also for a <i>Met</i> or <i>Not met</i> whose passage was not found). A human <i>Met</i> over
/// an engine <i>Uncertain</i> gets none; a human <i>Uncertain</i> over an engine <i>Met</i> does; <i>Not met</i> gets none
/// (B-118). Pure.
/// </summary>
public static class UncertainRows
{
    public static bool IsUncertainAsSeen(MatchVerdict shown, MatchVerdict? human) => (human ?? shown) == MatchVerdict.Uncertain;

    /// <summary>The rows seen as <i>Uncertain</i>, in the assessment's order.</summary>
    public static IReadOnlyList<OpenedMatchRow> Of(IEnumerable<OpenedMatchRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return [.. rows.Where(r => IsUncertainAsSeen(r.ShownVerdict, r.HumanVerdict)).OrderBy(r => r.Place)];
    }
}
