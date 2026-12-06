using System.Reflection;
using System.Text.RegularExpressions;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.ArchitectureTests.Planted.Comparisons;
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

    /// <summary>Every public member of the type and of the types it holds (list items included), by path, named like a ranking.</summary>
    internal static IReadOnlyList<string> RankingMembers(Type type) => [.. Walk(type, type.Name, [])];

    private static IEnumerable<string> Walk(Type type, string path, HashSet<Type> seen)
    {
        if (!seen.Add(type) || type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(decimal))
        {
            yield break;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            foreach (string found in Walk(type.GetGenericArguments()[0], $"{path}.Item", seen))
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
            if (RankingMember().IsMatch(name))
            {
                yield return $"{path}.{name}";
            }

            if (memberType is not null)
            {
                foreach (string found in Walk(Nullable.GetUnderlyingType(memberType) ?? memberType, $"{path}.{name}", seen))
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
}
