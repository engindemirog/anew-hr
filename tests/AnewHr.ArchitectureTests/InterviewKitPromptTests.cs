using System.Reflection;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;
using Shouldly;
using static AnewHr.ArchitectureTests.MatchAssessmentPromptTests;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0018, AC-3 (S2, S7; A9; plan amendment A-2): the interview kit's prompt is, per <i>Uncertain</i> criterion, its
/// number, text, type and note, its row's explanation and accepted passages, and the question language — nothing else. The
/// new source "match explanation" (and the passages, on the masked-CV-evidence source) is reachable only from spec 0016's
/// stored evidence: an <see cref="OpenedMatchRow"/> is made only by <see cref="MatchAssessmentReading"/>, which opens it;
/// only the kit's input turns one into prompt text; nothing of the kit opens a CV itself. Each rule reports its planted
/// violation (<c>Planted.InterviewKitPrompt</c>).
/// </summary>
public sealed class InterviewKitPromptTests
{
    private const string KitFeature = "AnewHr.Application.Features.InterviewKits";
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.InterviewKitPrompt";

    private static readonly string[] ProductAssemblies = ["AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI"];

    private static (string Name, Type Type)[] Members(Type input) =>
        [.. input.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.Name != "EqualityContract").Select(p => (p.Name, p.PropertyType))];

    [Fact]
    public void AC3_A9_the_kit_s_prompt_inputs_hold_the_uncertain_criteria_their_evidence_and_the_language_only()
    {
        Type[] inputs = [typeof(InterviewQuestionInput), typeof(InterviewCriterionInput)];
        inputs.SelectMany(PromptBoundaryTests.Violations).ShouldBeEmpty();
        Members(typeof(InterviewQuestionInput)).ShouldBe([("Criteria", typeof(IReadOnlyList<InterviewCriterionInput>)), ("QuestionLanguage", typeof(PromptText))]);
        Members(typeof(InterviewCriterionInput)).ShouldBe(
            [("Number", typeof(int)), ("Text", typeof(PromptText)), ("Type", typeof(CriterionType)), ("Note", typeof(PromptText)), ("Explanation", typeof(PromptText)),
             ("Evidence", typeof(IReadOnlyList<PromptText>))]);
    }

    [Fact]
    public void AC3_A9_the_kit_s_task_is_a_static_readonly_field_of_the_task_list()
    {
        FieldInfo field = typeof(InterviewQuestionTasks).GetField(nameof(InterviewQuestionTasks.Suggest))!;
        (field.IsStatic, field.IsInitOnly, typeof(InterviewQuestionTasks).Namespace).ShouldBe((true, true, "AnewHr.Application.Common.Engine.Tasks"));
    }

    [Fact]
    public void AC3_the_match_explanation_and_passage_sources_have_no_string_factory()
    {
        typeof(PromptText).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(PromptText.FromMatchExplanation))
            .ShouldHaveSingleItem().GetParameters().Select(p => p.ParameterType).ShouldBe([typeof(OpenedMatchRow)]);
        typeof(PromptText).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(PromptText.FromMatchPassages))
            .ShouldHaveSingleItem().GetParameters().Select(p => p.ParameterType).ShouldBe([typeof(OpenedMatchRow)]);
        typeof(OpenedMatchRow).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
        Enum.GetNames<PromptTextSource>().ShouldContain(nameof(PromptTextSource.MatchExplanation));
    }

    [Fact]
    public void AC3_S7_only_the_matrix_s_reading_makes_an_opened_row()
    {
        Callers(typeof(OpenedMatchRow), ".ctor", ProductAssemblies).ShouldBe([typeof(MatchAssessmentReading).FullName!]);
    }

    [Fact]
    public void AC3_S7_only_the_kit_s_input_turns_an_opened_row_into_prompt_text()
    {
        Callers(typeof(PromptText), nameof(PromptText.FromMatchExplanation), ProductAssemblies).ShouldBe([typeof(InterviewQuestionInput).FullName!]);
        Callers(typeof(PromptText), nameof(PromptText.FromMatchPassages), ProductAssemblies).ShouldBe([typeof(InterviewQuestionInput).FullName!]);
    }

    [Fact]
    public void AC3_S2_nothing_of_the_kit_opens_a_cv_itself()
    {
        CvOpeners(KitFeature).ShouldBeEmpty("the kit reads the masked text only through CvReading.MaskedPagesAsync, and the evidence only through MatchAssessmentReading");
    }

    [Theory]
    [InlineData("age or date of birth")]
    [InlineData("gender")]
    [InlineData("marital or family status")]
    [InlineData("pregnancy or children")]
    [InlineData("religion or belief")]
    [InlineData("ethnic origin or race")]
    [InlineData("nationality or citizenship")]
    [InlineData("health or disability")]
    [InlineData("political opinion")]
    [InlineData("union membership")]
    [InlineData("sexual orientation")]
    [InlineData("military service")]
    [InlineData("appearance")]
    public void AC3_the_instructions_name_each_protected_characteristic_of_the_spec(string characteristic)
    {
        InterviewQuestionTasks.Suggest.Instructions.ShouldContain("Never ask about, refer to or hint at");
        InterviewQuestionTasks.Suggest.Instructions.ShouldContain(characteristic);
    }

    [Fact]
    public void AC3_self_test_each_planted_violation_is_reported()
    {
        Callers(typeof(OpenedMatchRow), ".ctor", "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedRowMaker"]);
        Callers(typeof(PromptText), nameof(PromptText.FromMatchExplanation), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedExplanationQuote"]);
        Callers(typeof(PromptText), nameof(PromptText.FromMatchPassages), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedExplanationQuote"]);
    }
}
