using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using Shouldly;

namespace AnewHr.EngineEvaluation;

/// <summary>
/// The engine evaluation set of the interview kit (spec 0018, AC-1 and AC-2; docs/testing.md, Engine evaluation): the
/// synthetic masked CVs of spec 0016's set in English and Turkish, the <i>Uncertain</i> criteria sent with their accepted
/// passages, and replayed answers, each with the outcome the product must reach — whether the answer is read at all
/// (spec 0013's strict shape), and which suggestions <see cref="SuggestionFilter"/> keeps (by criterion, in order) and how
/// many it sets aside by the rules and as touching a protected characteristic. The replays are authored, not recorded from
/// a provider (B-88): they prove the product's handling of answers, not a model's quality. No test here reaches a provider.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InterviewQuestionEvaluationTests
{
    private const string PageBreak = "~~~~ page ~~~~";

    private static string Root => AppContext.BaseDirectory;

    private static string[] ReplayFiles =>
        [.. Directory.GetFiles(Path.Combine(Root, "KitReplays"), "*.json").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    public static TheoryData<string> Replays => [.. ReplayFiles];

    private static (ExplanationQuoteCheck Cv, IReadOnlyList<FilterCriterion> Sent, string Answer, JsonElement Expected) Load(string replay)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "KitReplays", replay)));
        JsonElement root = document.RootElement;
        string text = File.ReadAllText(Path.Combine(Root, "MaskedCvs", root.GetProperty("cv").GetString()!)).ReplaceLineEndings("\n");
        IReadOnlyList<FilterCriterion> sent =
        [
            .. root.GetProperty("criteria").EnumerateArray().Select(c => new FilterCriterion(
                c.GetProperty("number").GetInt32(), Guid.NewGuid(), c.GetProperty("text").GetString()!, c.GetProperty("note").GetString()!,
                [.. c.GetProperty("passages").EnumerateArray().Select(p => p.GetString()!)])),
        ];
        return (ExplanationQuoteCheck.Of(text.Split($"\n{PageBreak}\n")), sent, root.GetProperty("answer").GetRawText(), root.GetProperty("expected").Clone());
    }

    [Fact]
    public void AC2_the_set_holds_English_and_Turkish_answers_and_every_case_the_plan_names()
    {
        ReplayFiles.ShouldBe(
        [
            "data-engineer-en-cv-quote.json", "data-engineer-en-duplicates.json", "data-engineer-en-empty.json", "data-engineer-en-over-long.json",
            "data-engineer-en-protected.json", "data-engineer-en-typical.json", "data-engineer-en-unknown-criterion.json", "data-engineer-en-unreadable.json",
            "muhasebe-tr-typical.json",
        ]);
    }

    [Theory]
    [MemberData(nameof(Replays))]
    public void AC2_each_replayed_answer_reaches_its_expected_outcome(string replay)
    {
        (ExplanationQuoteCheck cv, IReadOnlyList<FilterCriterion> sent, string answer, JsonElement expected) = Load(replay);

        bool read = StrictAnswerReader.TryRead(answer, out InterviewQuestionAnswer? value);

        read.ShouldBe(expected.GetProperty("readable").GetBoolean(), replay);
        if (!read)
        {
            return;
        }

        value!.Satisfies(InterviewQuestionInput.Of([], "en")).ShouldBeTrue(replay);
        FilteredSuggestions result = SuggestionFilter.Apply(value.Suggestions, sent, cv, ProtectedWords.Product);

        result.Kept.Select(k => k.CriterionNumber).ShouldBe(expected.GetProperty("kept").EnumerateArray().Select(n => n.GetInt32()), replay);
        (result.SetAsideByRules, result.SetAsideProtected).ShouldBe((expected.GetProperty("rules").GetInt32(), expected.GetProperty("protected").GetInt32()), replay);
    }

    [Fact]
    public void AC1_Turkish_questions_stay_in_Turkish_and_a_word_that_only_starts_like_a_protected_one_is_kept()
    {
        (ExplanationQuoteCheck cv, IReadOnlyList<FilterCriterion> sent, string answer, _) = Load("muhasebe-tr-typical.json");
        StrictAnswerReader.TryRead(answer, out InterviewQuestionAnswer? value).ShouldBeTrue();

        FilteredSuggestions result = SuggestionFilter.Apply(value!.Suggestions, sent, cv, ProtectedWords.Product);

        result.Kept[0].Question.ShouldBe("e-Fatura sürecinde yaşadığınız en zor hatayı nasıl çözdünüz?", "'yaşadığınız' is not 'yaş'");
        result.Kept.ShouldAllBe(k => k.Question.Any(c => "çğıöşüİ".Contains(c)));
    }
}
