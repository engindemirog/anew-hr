using System.Reflection;
using System.Runtime.CompilerServices;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0014, AC-9 (VERIFY round 1, L-1; Known traps: MVC logs action arguments at Trace through a record's generated
/// <c>ToString</c>): every request, answer and view record of the Suggestions feature — the Application's commands,
/// queries, engine answer and views, and the WebAPI's request bodies — declares its own <c>ToString</c>, so neither a
/// person's edited words nor the engine's are printed by the compiler's member-by-member text. What each override prints
/// is pinned by <c>SuggestionCommandTests.S0014_requests_and_views_never_print…</c>; this rule makes a missing one fail.
/// </summary>
public sealed class CriteriaSuggestionRedactionTests
{
    /// <summary>A record: the compiler gives it a <c>&lt;Clone&gt;$</c> method.</summary>
    private static bool IsRecord(Type type) => type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null;

    /// <summary>The record's own <c>ToString</c> is written by hand, not synthesized by the compiler.</summary>
    internal static bool OverridesToString(Type type) =>
        type.GetMethod(nameof(ToString), BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, Type.EmptyTypes) is { } method
        && method.GetCustomAttribute<CompilerGeneratedAttribute>() is null;

    internal static string[] Violations(IEnumerable<Type> types) =>
        [.. types.Where(IsRecord).Where(t => !OverridesToString(t)).Select(t => t.FullName!).Order()];

    private static IEnumerable<Type> SuggestionRecords() =>
        ApplicationAssembly.GetTypes().Where(CriteriaSuggestionRolesTests.IsSuggestionType)
            .Concat(WebApiAssembly.GetTypes().Where(t => t.Name.Contains("Suggestion", StringComparison.Ordinal)))
            .Where(IsRecord);

    [Fact]
    public void S0014_AC9_the_scan_sees_every_suggestion_request_answer_and_view()
    {
        SuggestionRecords().Select(t => t.Name).ShouldBe(
            [
                "AcceptSuggestionCommand", "DismissSuggestionCommand", "SuggestCriteriaCommand", "GetCriteriaSuggestionsQuery",
                "CriteriaSuggestionInput", "CriteriaSuggestionAnswer", "CriteriaSuggestionAnswerItem", "CriterionEdit",
                "CriteriaSuggestionsView", "SuggestionRunView", "SuggestionView", "AcceptedSuggestion",
                "AcceptSuggestionRequest",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void S0014_AC9_every_suggestion_request_answer_and_view_overrides_ToString()
    {
        Violations(SuggestionRecords()).ShouldBeEmpty("a record without its own ToString prints every member, and MVC logs it at Trace");
    }

    [Fact]
    public void S0014_AC9_self_test_a_record_without_its_own_ToString_is_reported_and_one_with_it_is_not()
    {
        Violations([typeof(PlantedLeakyRequest), typeof(PlantedRedactedRequest), typeof(PlantedPlainClass)])
            .ShouldBe([typeof(PlantedLeakyRequest).FullName!]);
    }

    public sealed record PlantedLeakyRequest(string Text, string Note);

    public sealed record PlantedRedactedRequest(string Text, string Note)
    {
        public override string ToString() => nameof(PlantedRedactedRequest);
    }

    public sealed class PlantedPlainClass(string text)
    {
        public string Text { get; } = text;
    }
}
