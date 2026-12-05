using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.Criteria.Suggestions;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.EngineEvaluation;

/// <summary>
/// The engine evaluation set of the posting-to-criteria converter (spec 0014, AC-3; docs/testing.md, Engine evaluation).
/// Synthetic postings in English and Turkish (no real person, organization or contact in them) and replayed answers,
/// each with the outcome the converter must reach: whether the answer is read at all (spec 0013's strict shape), and
/// which suggestions are kept, in order, and how many are set aside. The replays are authored, not recorded from a
/// provider (backlog B-88): they prove the converter's handling of answers, not a model's quality. No test here reaches
/// a provider.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CriteriaSuggestionEvaluationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 2, 0, TimeSpan.Zero);

    private static string Root => AppContext.BaseDirectory;

    private static string[] ReplayFiles =>
        [.. Directory.GetFiles(Path.Combine(Root, "Replays"), "*.json").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    public static TheoryData<string> Replays => [.. ReplayFiles];

    private static (string Posting, string Answer, JsonElement Expected) Load(string replay)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "Replays", replay)));
        JsonElement root = document.RootElement;
        string posting = File.ReadAllText(Path.Combine(Root, "Postings", root.GetProperty("posting").GetString()!));
        return (posting, root.GetProperty("answer").GetRawText(), root.GetProperty("expected").Clone());
    }

    [Fact]
    public void AC3_the_set_holds_an_English_and_a_Turkish_posting_and_every_case_the_criterion_names()
    {
        Directory.GetFiles(Path.Combine(Root, "Postings")).Select(Path.GetFileName).ShouldBe(["backend-en.txt", "muhasebe-tr.txt"], ignoreOrder: true);
        ReplayFiles.ShouldBe(
            ["backend-en-31.json", "backend-en-empty.json", "backend-en-limits.json", "backend-en-missing-field.json", "backend-en-typical.json",
             "backend-en-wrong-shape.json", "muhasebe-tr-typical.json"]);
    }

    [Theory]
    [MemberData(nameof(Replays))]
    public void AC3_each_replayed_answer_reaches_its_expected_outcome(string replay)
    {
        (string posting, string answer, JsonElement expected) = Load(replay);

        bool read = StrictAnswerReader.TryRead(answer, out CriteriaSuggestionAnswer? value);

        read.ShouldBe(expected.GetProperty("readable").GetBoolean(), replay);
        if (!read)
        {
            return;
        }

        Position position = Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 1, "Synthetic", "Evaluation", null, posting, Guid.NewGuid(), Now);
        CriteriaSuggestionRun run = CriteriaSuggestionRun.FromAnswer(Guid.NewGuid(), position, Guid.NewGuid(), Now, "claude-opus-5-5", "eval/criteria-suggestion-1", value!.ToSuggested(), Guid.NewGuid);

        run.Suggestions.Select(s => s.Text).ShouldBe(expected.GetProperty("kept").EnumerateArray().Select(e => e.GetString()!), replay);
        run.SetAsideCount.ShouldBe(expected.GetProperty("setAside").GetInt32(), replay);

        // Kept exactly as the engine wrote them: nothing repaired, and every kept passage is in the posting.
        CriteriaSuggestionAnswerItem[] given = [.. value.Suggestions];
        foreach (CriterionSuggestion kept in run.Suggestions)
        {
            CriteriaSuggestionAnswerItem source = given.First(g => g.Text == kept.Text && g.PostingPassage == kept.PostingPassage);
            (kept.VerifiabilityNote, kept.PostingPassage).ShouldBe((source.VerifiabilityNote, source.PostingPassage));
            PostingPassage.IsIn(kept.PostingPassage, posting).ShouldBeTrue(kept.Text);
        }
    }

    [Fact]
    public void AC3_the_Turkish_suggestions_stay_in_the_posting_s_language_and_types()
    {
        (string posting, string answer, _) = Load("muhasebe-tr-typical.json");
        StrictAnswerReader.TryRead(answer, out CriteriaSuggestionAnswer? value).ShouldBeTrue();
        Position position = Position.Create(Guid.NewGuid(), Guid.NewGuid(), 2026, 1, "Synthetic", "Evaluation", null, posting, Guid.NewGuid(), Now);

        CriteriaSuggestionRun run = CriteriaSuggestionRun.FromAnswer(Guid.NewGuid(), position, Guid.NewGuid(), Now, "claude-opus-5-5", "eval/criteria-suggestion-1", value!.ToSuggested(), Guid.NewGuid);

        run.Suggestions.Select(s => (s.Text, s.Type)).ShouldBe(
        [
            ("Genel muhasebede en az 3 yıl deneyim", CriterionType.Required),
            ("İktisat, İşletme veya Maliye mezunu", CriterionType.Required),
            ("Vergi mevzuatı, e-Defter ve e-Fatura bilgisi", CriterionType.Required),
            ("İleri düzey Excel", CriterionType.Required),
            ("ERP sistemi deneyimi", CriterionType.Preferred),
        ]);
    }
}
