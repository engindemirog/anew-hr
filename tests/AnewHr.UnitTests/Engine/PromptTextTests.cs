using System.Reflection;
using System.Text.Json;
using AnewHr.Application.Common.Engine;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-6 (S2, S7): a prompt text comes only from a listed source and never shows its content in a log line.</summary>
public sealed class PromptTextTests
{
    [Fact]
    public void AC6_a_prompt_text_is_made_only_by_the_named_factories_of_the_listed_sources()
    {
        typeof(PromptText).IsSealed.ShouldBeTrue();
        typeof(PromptText).GetConstructors(BindingFlags.Instance | BindingFlags.Public).ShouldBeEmpty();
        typeof(PromptText).GetMethods(BindingFlags.Static | BindingFlags.Public).Select(m => m.Name)
            .ShouldBe(
                [nameof(PromptText.FromPostingText), nameof(PromptText.FromCriterionText), nameof(PromptText.FromCriterionNote),
                 nameof(PromptText.FromMaskedCvEvidence), nameof(PromptText.FromLanguageTag), // spec 0016 adds the masked CV evidence and the language tag
                 nameof(PromptText.FromMatchExplanation), nameof(PromptText.FromMatchPassages)], // spec 0018: an opened match row's explanation and passages
                ignoreOrder: true);

        PromptText.FromPostingText("p").Source.ShouldBe(PromptTextSource.PostingText);
        PromptText.FromCriterionText("c").Source.ShouldBe(PromptTextSource.CriterionText);
        PromptText.FromCriterionNote("n").Source.ShouldBe(PromptTextSource.CriterionNote);
        PromptText.FromMaskedCvEvidence(new Application.Features.CandidateCvs.MaskedCvPage(1, "m")).Source.ShouldBe(PromptTextSource.MaskedCvEvidence);
        PromptText.FromLanguageTag("tr").Source.ShouldBe(PromptTextSource.LanguageTag);
        Application.Features.MatchAssessments.OpenedMatchRow row = InterviewKits.UncertainRowsTests.Row(1, Domain.CandidateEngine.MatchVerdict.Uncertain, null, "c", "e", "p");
        PromptText.FromMatchExplanation(row).Source.ShouldBe(PromptTextSource.MatchExplanation);
        PromptText.FromMatchPassages(row).ShouldHaveSingleItem().Source.ShouldBe(PromptTextSource.MaskedCvEvidence);
    }

    [Fact]
    public void A_prompt_text_is_written_as_a_plain_JSON_string_and_never_read_back()
    {
        string json = JsonSerializer.Serialize(PromptText.FromCriterionText("Ünlü + \"quoted\""));

        JsonSerializer.Deserialize<string>(json).ShouldBe("Ünlü + \"quoted\"");
        Should.Throw<NotSupportedException>(() => JsonSerializer.Deserialize<PromptText>("\"x\""));
    }

    [Fact]
    public void S7_its_text_form_names_the_source_and_length_only()
    {
        PromptText.FromPostingText("Contact Ayşe Yılmaz").ToString().ShouldBe("PromptText { Source = PostingText, Length = 19 }");
    }

    [Fact]
    public void S7_a_provider_key_shows_nothing_of_itself_and_refuses_to_become_JSON()
    {
        var key = ProviderApiKey.FromEntered("  " + EngineTestBed.KeyA + " ");

        key.Reveal().ShouldBe(EngineTestBed.KeyA);
        key.LastFour.ShouldBe("7Qx2");
        key.ToString().ShouldNotContain("7Qx2");
        key.ToString().ShouldNotContain("test-key");
        Should.Throw<NotSupportedException>(() => JsonSerializer.Serialize(new { key }));
        Should.Throw<ArgumentException>(() => ProviderApiKey.FromEntered("too-short"));
    }
}
