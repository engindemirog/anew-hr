using System.Reflection;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Recruiting;
using ArchUnitNET.Domain.Dependencies;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0016, AC-3 (S2, S7; A9): the match matrix's prompt is the masked CV text, the criteria and a language tag, and
/// nothing else. The new source "masked CV evidence" is reachable only from spec 0015's stored masked text: a
/// <see cref="MaskedCvPage"/> is made only by <see cref="CvReading"/> (which opens the masked text, never the original),
/// only the matrix's input turns one into prompt text, and nothing of the matrix opens a CV itself. Each rule reports its
/// planted violation (<c>Planted.MatchEvidence</c>).
/// </summary>
public sealed class MatchAssessmentPromptTests
{
    private const string MatchFeature = "AnewHr.Application.Features.MatchAssessments";
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.MatchEvidence";

    private static (string Name, Type Type)[] Members(Type input) =>
        [.. input.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.Name != "EqualityContract").Select(p => (p.Name, p.PropertyType))];

    [Fact]
    public void AC3_A9_the_matrix_s_prompt_inputs_hold_the_pages_the_criteria_and_the_language_only()
    {
        Type[] inputs = [typeof(MatchAssessmentInput), typeof(MatchCvPageInput), typeof(MatchCriterionInput)];
        inputs.SelectMany(PromptBoundaryTests.Violations).ShouldBeEmpty();
        Members(typeof(MatchAssessmentInput)).ShouldBe(
            [("CvPages", typeof(IReadOnlyList<MatchCvPageInput>)), ("Criteria", typeof(IReadOnlyList<MatchCriterionInput>)), ("ExplanationLanguage", typeof(PromptText))]);
        Members(typeof(MatchCvPageInput)).ShouldBe([("Page", typeof(int)), ("Text", typeof(PromptText))]);
        Members(typeof(MatchCriterionInput)).ShouldBe([("Number", typeof(int)), ("Text", typeof(PromptText)), ("Type", typeof(CriterionType)), ("Note", typeof(PromptText))]);
    }

    [Fact]
    public void AC3_A9_the_matrix_s_task_is_a_static_readonly_field_of_the_task_list()
    {
        FieldInfo field = typeof(MatchAssessmentTasks).GetField(nameof(MatchAssessmentTasks.Assess))!;
        (field.IsStatic, field.IsInitOnly, typeof(MatchAssessmentTasks).Namespace).ShouldBe((true, true, "AnewHr.Application.Common.Engine.Tasks"));
    }

    [Fact]
    public void AC3_the_masked_evidence_source_has_no_string_factory()
    {
        typeof(PromptText).GetMethod(nameof(PromptText.FromMaskedCvEvidence))!.GetParameters().Select(p => p.ParameterType).ShouldBe([typeof(MaskedCvPage)]);
        typeof(PromptText).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(PromptText.FromMaskedCvEvidence)).ShouldHaveSingleItem();
        typeof(MaskedCvPage).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
    }

    /// <summary>The outermost types of <paramref name="assemblies"/> that call <paramref name="member"/> of <paramref name="type"/>.</summary>
    internal static IReadOnlyList<string> Callers(Type type, string member, params string[] assemblies) =>
        [.. Architecture.Types
            .Where(t => assemblies.Any(a => t.Assembly.FullName.StartsWith(a, StringComparison.Ordinal)))
            .Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d =>
                d.TargetMember.DeclaringType.FullName == type.FullName && d.TargetMember.Name.StartsWith(member + "(", StringComparison.Ordinal)))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    private static readonly string[] ProductAssemblies = ["AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI"];

    [Fact]
    public void AC3_S2_only_CvReading_makes_a_masked_page()
    {
        Callers(typeof(MaskedCvPage), ".ctor", ProductAssemblies).ShouldBe([typeof(CvReading).FullName!]);
    }

    [Fact]
    public void AC3_S7_only_the_matrix_s_input_turns_a_masked_page_into_prompt_text()
    {
        Callers(typeof(PromptText), nameof(PromptText.FromMaskedCvEvidence), ProductAssemblies).ShouldBe([typeof(MatchAssessmentInput).FullName!]);
    }

    /// <summary>What only Recruiting's CV feature may touch: the sealer, the sealed parts, the stored document and the CV rows.</summary>
    private static readonly Type[] CvInternals = [typeof(ICvSealer), typeof(CvPart), typeof(CvBinding), typeof(CvEvidenceDocument), typeof(ICandidateCvRepository), typeof(CandidateCv)];

    /// <summary>Types in <paramref name="namespacePrefix"/> that depend on a CV internal: they could open the original file.</summary>
    internal static IReadOnlyList<string> CvOpeners(string namespacePrefix) =>
        [.. Architecture.Types
            .Where(t => t.Namespace.FullName.StartsWith(namespacePrefix, StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => CvInternals.Any(i => d.Target.FullName == i.FullName)))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    [Fact]
    public void AC3_S2_nothing_of_the_matrix_opens_a_cv_itself()
    {
        CvOpeners(MatchFeature).ShouldBeEmpty("the matrix reads the masked text only through CvReading.MaskedPagesAsync");
    }

    [Fact]
    public void AC3_self_test_each_planted_violation_is_reported()
    {
        Callers(typeof(MaskedCvPage), ".ctor", "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedPageMaker"]);
        Callers(typeof(PromptText), nameof(PromptText.FromMaskedCvEvidence), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedEvidenceFromPage"]);
        CvOpeners(PlantedNamespace).ShouldBe([$"{PlantedNamespace}.PlantedCvOpener"]);
    }
}
