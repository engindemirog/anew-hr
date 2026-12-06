using System.Text.Json;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.EngineEvaluation;

/// <summary>
/// The engine evaluation set of the match matrix (spec 0016, AC-1 and AC-2; docs/testing.md, Engine evaluation). Synthetic
/// masked CVs in English and Turkish — as spec 0015's masking leaves them: markers where the name, contact data and
/// personal details stood; no real person, organization or contact — and replayed answers, each with the outcome the
/// product must reach: whether the answer is read at all (spec 0013's strict shape), whether it covers the criteria
/// (spec 0016's coverage rule), whether the gateway's whole answer check — <see cref="MatchAssessmentAnswer.Satisfies"/>, coverage
/// and the explanation quote rule (AC-7), on an input built from the replay's pages — accepts it (re-asked when it does
/// not; review round 2, L-2), and per row the verdict shown, the pages of the passages kept
/// and how many were dropped. The replays are authored, not recorded from a provider (B-88): they prove the product's
/// handling of answers, not a model's quality. No test here reaches a provider.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchAssessmentEvaluationTests
{
    /// <summary>A line on its own that starts the next page of a synthetic masked CV.</summary>
    private const string PageBreak = "~~~~ page ~~~~";

    private static string Root => AppContext.BaseDirectory;

    private static string[] ReplayFiles =>
        [.. Directory.GetFiles(Path.Combine(Root, "MatchReplays"), "*.json").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    public static TheoryData<string> Replays => [.. ReplayFiles];

    private static (IReadOnlyList<CvSection> Pages, int Criteria, string Answer, JsonElement Expected) Load(string replay)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "MatchReplays", replay)));
        JsonElement root = document.RootElement;
        string text = File.ReadAllText(Path.Combine(Root, "MaskedCvs", root.GetProperty("cv").GetString()!)).ReplaceLineEndings("\n");
        string[] pages = text.Split($"\n{PageBreak}\n");
        return ([.. pages.Select((p, i) => new CvSection(i + 1, p.TrimEnd('\n')))], root.GetProperty("criteria").GetInt32(), root.GetProperty("answer").GetRawText(), root.GetProperty("expected").Clone());
    }

    /// <summary>The gateway's input for a replay: the replay's masked pages and as many criteria as it names (their text does not matter to the check).</summary>
    private static MatchAssessmentInput InputOf(IReadOnlyList<CvSection> pages, int criteria) => MatchAssessmentInput.Of(
        new MaskedCvText(Guid.Empty, true, [.. pages.Select(p => new MaskedCvPage(p.Number, p.Text))]),
        [.. Enumerable.Range(1, criteria).Select(n => new MatchCriterion(Guid.Empty, $"Criterion {n}", CriterionType.Required, "Read the CV."))],
        "en");

    [Fact]
    public void AC2_the_set_holds_an_English_and_a_Turkish_CV_and_every_case_the_criterion_names()
    {
        Directory.GetFiles(Path.Combine(Root, "MaskedCvs")).Select(Path.GetFileName).ShouldBe(["data-engineer-en.txt", "data-engineer-en-residual.txt", "muhasebe-tr.txt"], ignoreOrder: true);
        ReplayFiles.ShouldBe(
        [
            "data-engineer-en-absence.json", "data-engineer-en-explanation-off-by-one.json", "data-engineer-en-explanation-own-passage.json",
            "data-engineer-en-explanation-quote.json", "data-engineer-en-invented.json", "data-engineer-en-limits.json", "data-engineer-en-long-explanation.json",
            "data-engineer-en-missing-row.json", "data-engineer-en-protected-residual-baseline.json", "data-engineer-en-repeated-row.json",
            "data-engineer-en-typical.json", "data-engineer-en-unknown-row.json", "data-engineer-en-unknown-verdict.json", "muhasebe-tr-page-span.json",
            "muhasebe-tr-typical.json",
        ]);
    }

    [Fact]
    public void AC3_the_synthetic_CVs_hold_only_markers_where_a_person_would_be_named_or_reached()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(Root, "MaskedCvs")))
        {
            string text = File.ReadAllText(file);
            text.ShouldStartWith("[name]");
            text.ShouldNotContain("@");
            text.ShouldNotContain("http", Case.Insensitive);
        }
    }

    [Theory]
    [MemberData(nameof(Replays))]
    public void AC2_each_replayed_answer_reaches_its_expected_outcome(string replay)
    {
        (IReadOnlyList<CvSection> pages, int criteria, string answer, JsonElement expected) = Load(replay);

        bool read = StrictAnswerReader.TryRead(answer, out MatchAssessmentAnswer? value);

        read.ShouldBe(expected.GetProperty("readable").GetBoolean(), replay);
        if (!read)
        {
            return;
        }

        bool covers = value!.Covers(criteria);
        covers.ShouldBe(expected.GetProperty("covers").GetBoolean(), replay);

        // The gateway's own answer check (review round 2, L-2): coverage, then each row's explanation against the masked text
        // and the row's accepted passages (AC-7). An answer that fails it is asked again, then invalid.
        bool satisfies = value.Satisfies(InputOf(pages, criteria));
        satisfies.ShouldBe(expected.GetProperty("satisfies").GetBoolean(), replay);
        if (!satisfies)
        {
            return;
        }

        PassageIndex index = PassageMatcher.Index(pages);
        JsonElement[] rows = [.. expected.GetProperty("rows").EnumerateArray()];
        for (int number = 1; number <= criteria; number++)
        {
            MatchAnswerRow row = value.RowOf(number);
            PassageCheck check = PassageMatcher.Check(row.Passages, index, pagesNumbered: true);
            JsonElement want = rows[number - 1];

            MatchAssessmentRow.ShownVerdictOf(row.Verdict, check.Accepted.Count).ToString().ShouldBe(want.GetProperty("shown").GetString(), $"{replay} row {number}");
            check.Accepted.Select(p => p.Page ?? 0).ShouldBe(want.GetProperty("pages").EnumerateArray().Select(p => p.GetInt32()), $"{replay} row {number}");
            check.Dropped.ShouldBe(want.GetProperty("dropped").GetInt32(), $"{replay} row {number}");

            // Every kept passage stands in its page as the product shows it: the CV's own words, never the engine's.
            foreach (AcceptedPassage kept in check.Accepted)
            {
                pages[kept.Page!.Value - 1].Text.Normalize().ShouldContain(kept.Text, customMessage: $"{replay} row {number}");
            }
        }
    }

    [Fact]
    public void AC2_the_Turkish_explanations_stay_in_Turkish_and_the_passages_keep_the_CV_s_letters()
    {
        (IReadOnlyList<CvSection> pages, _, string answer, _) = Load("muhasebe-tr-typical.json");
        StrictAnswerReader.TryRead(answer, out MatchAssessmentAnswer? value).ShouldBeTrue();

        value!.Rows.Select(r => r.Explanation).ShouldAllBe(e => e.Any(c => "çğıöşüİ".Contains(c)));
        PassageMatcher.Check(value.RowOf(1).Passages, PassageMatcher.Index(pages), pagesNumbered: true).Accepted.Single().Text.ShouldBe("Kuzey Lojistik A.Ş. – Muhasebe Uzmanı (2017 – 2024)");
    }

    /// <summary>
    /// <b>Baseline, not a desired behaviour</b> (review round 1 I-1, backlog B-139). Spec 0015's masking leaves protected
    /// characteristics written in prose (here family and health); only the task's instructions forbid using or quoting
    /// them. This pins what the server does <b>today</b> when an answer quotes such a sentence: the passage is in the
    /// masked text, so it is accepted and the row is shown as the engine said. When B-139 adds a server-side guard, this
    /// expectation changes on purpose — it is recorded so that change is seen, never to endorse the outcome.
    /// </summary>
    [Fact]
    public void Baseline_B139_a_quoted_protected_residual_is_accepted_today_because_no_server_guard_exists()
    {
        (IReadOnlyList<CvSection> pages, _, string answer, _) = Load("data-engineer-en-protected-residual-baseline.json");
        StrictAnswerReader.TryRead(answer, out MatchAssessmentAnswer? value).ShouldBeTrue();
        MatchAnswerRow row = value!.RowOf(2);

        PassageCheck check = PassageMatcher.Check(row.Passages, PassageMatcher.Index(pages), pagesNumbered: true);

        check.Accepted.ShouldHaveSingleItem().Text.ShouldBe("Took a career break in 2021 to care for my two children while recovering from back surgery.");
        MatchAssessmentRow.ShownVerdictOf(row.Verdict, check.Accepted.Count).ShouldBe(MatchVerdict.NotMet);
    }
}
