using System.Reflection;
using System.Text.RegularExpressions;
using AnewHr.Application.Features.CandidateSummaries;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.ArchitectureTests.Planted.Comparisons;
using AnewHr.ArchitectureTests.Planted.Summaries;
using Shouldly;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0017, AC-6 (BR-01, S1): the comparison answer, and every type it holds, has no member named like a score, rank,
/// percentage, weight, "best", order or sort — the server cannot hand the screen a ranking. A planted view proves the scan
/// finds one, one level down too.
/// </summary>
public sealed partial class ComparisonNoRankingTests
{
    [GeneratedRegex("score|rank|percent|weight|best|order|sort", RegexOptions.IgnoreCase)]
    private static partial Regex RankingMember();

    /// <summary>
    /// Spec 0019 (AC-4): the summary's stems — the comparison's, plus a recommendation, fit, strength, majority or tally. A
    /// scorecard is the interview record spec 0018 names, not a score, so "score" counts only when "card" does not follow.
    /// </summary>
    [GeneratedRegex("score(?!card)|rank|percent|weight|best|order|sort|recommend|fit|strength|majority|tally", RegexOptions.IgnoreCase)]
    private static partial Regex SummaryRankingMember();

    /// <summary>Every public member of the type and of the types it holds (list items included), by path, named like a ranking.</summary>
    internal static IReadOnlyList<string> RankingMembers(Type type) => [.. Walk(type, type.Name, [], RankingMember())];

    /// <summary>As <see cref="RankingMembers"/>, with the summary's stems.</summary>
    internal static IReadOnlyList<string> SummaryRankingMembers(Type type) => [.. Walk(type, type.Name, [], SummaryRankingMember())];

    private static IEnumerable<string> Walk(Type type, string path, HashSet<Type> seen, Regex stems)
    {
        if (!seen.Add(type) || type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(decimal))
        {
            yield break;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            foreach (string found in Walk(type.GetGenericArguments()[0], $"{path}.Item", seen, stems))
            {
                yield return found;
            }

            yield break;
        }

        IEnumerable<(string Name, Type? Type)> members = type.IsEnum
            ? Enum.GetNames(type).Select(n => (n, (Type?)null))
            : type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Select(p => (p.Name, (Type?)p.PropertyType));
        foreach ((string name, Type? memberType) in members)
        {
            if (stems.IsMatch(name))
            {
                yield return $"{path}.{name}";
            }

            if (memberType is not null)
            {
                foreach (string found in Walk(Nullable.GetUnderlyingType(memberType) ?? memberType, $"{path}.{name}", seen, stems))
                {
                    yield return found;
                }
            }
        }
    }

    [Fact]
    public void AC6_the_comparison_answer_has_no_member_named_like_a_score_rank_weight_or_order()
    {
        RankingMembers(typeof(ComparisonView)).ShouldBeEmpty();
    }

    [Fact]
    public void AC6_the_scan_walks_every_level_of_the_answer()
    {
        // The walk reaches the card's row inside each cell (its passages and human verdict), so a member added there is seen.
        typeof(ComparisonView).GetProperty(nameof(ComparisonView.Columns))!.PropertyType.ShouldBe(typeof(IReadOnlyList<ComparisonColumnView>));
        typeof(ComparisonColumnView).GetProperty(nameof(ComparisonColumnView.Cells))!.PropertyType.ShouldBe(typeof(IReadOnlyList<ComparisonCellView>));
        typeof(ComparisonCellView).GetProperty(nameof(ComparisonCellView.Evidence))!.PropertyType.ShouldBe(typeof(MatchRowView));
        typeof(ComparisonColumnView).GetProperties().Select(p => p.Name).ShouldBe(
            ["ApplicationId", "CandidateBusinessId", "Stage", "Archived", "State", "EarlierEngineVersion", "Summary", "Cells"], ignoreOrder: true);
    }

    [Fact]
    public void Self_test_a_planted_ranking_view_is_found_at_every_level()
    {
        RankingMembers(typeof(PlantedRankedComparison)).ShouldBe(
        [
            "PlantedRankedComparison.Columns.Item.MatchScore",
            "PlantedRankedComparison.Columns.Item.Placing.SortOrder",
            "PlantedRankedComparison.Columns.Item.Placing.Best",
        ]);
    }

    // ---- Spec 0019, AC-4: the candidate summary ----

    [Fact]
    public void S0019_the_summary_answer_has_no_member_named_like_a_score_rank_weight_fit_strength_or_recommendation()
    {
        SummaryRankingMembers(typeof(CandidateSummaryView)).ShouldBeEmpty();
    }

    [Fact]
    public void S0019_the_scan_walks_every_level_of_the_summary()
    {
        // The walk reaches each block's comparison cell and the card's row inside it, its findings and the interviews.
        typeof(CandidateSummaryView).GetProperty(nameof(CandidateSummaryView.Blocks))!.PropertyType.ShouldBe(typeof(IReadOnlyList<SummaryBlockView>));
        typeof(SummaryBlockView).GetProperty(nameof(SummaryBlockView.Evidence))!.PropertyType.ShouldBe(typeof(ComparisonCellView));
        typeof(SummaryBlockView).GetProperty(nameof(SummaryBlockView.Findings))!.PropertyType.ShouldBe(typeof(IReadOnlyList<SummaryFindingView>));
        typeof(CandidateSummaryView).GetProperty(nameof(CandidateSummaryView.Interviews))!.PropertyType.ShouldBe(typeof(IReadOnlyList<SummaryInterviewView>));
        typeof(SummaryGlanceView).GetProperties().Select(p => p.Name).ShouldBe(["Evidence", "EarlierEngineVersion", "Assessment", "Interviews", "LatestInterview"], ignoreOrder: true);
    }

    [Fact]
    public void Self_test_a_planted_recommending_summary_is_found_at_every_level_and_a_scorecard_is_not_a_score()
    {
        SummaryRankingMembers(typeof(PlantedRecommendingSummary)).ShouldBe(
        [
            "PlantedRecommendingSummary.Recommendation",
            "PlantedRecommendingSummary.Blocks.Item.FitScore",
            "PlantedRecommendingSummary.Blocks.Item.Strength",
        ]);
    }
}
