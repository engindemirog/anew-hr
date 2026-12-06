using System.Reflection;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using Shouldly;
using static AnewHr.ArchitectureTests.MatchAssessmentPromptTests;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0016, AC-6 and AC-9 (S6): one write path each. Only <see cref="MatchAssessmentRun"/> seals a row's words and
/// stores an assessment; only <see cref="MatchHumanVerdicts"/> stores a human verdict; nothing outside the domain builds
/// a row, and the matrix never changes an application's stage (<see cref="NoSilentStageChangeTests"/>). The records
/// cannot be altered once made and hold no free text but the model, version and language tag (an assessment) and the
/// note (in its own row). Planted types prove each scan finds a stray writer.
/// </summary>
public sealed class MatchWritePathTests
{
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.MatchWriters";

    private static readonly string[] Product = ["AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI"];

    [Fact]
    public void AC9_only_the_run_seals_a_row_s_words_and_stores_an_assessment()
    {
        Callers(typeof(IMatchEvidenceSealer), nameof(IMatchEvidenceSealer.Seal), Product).ShouldBe([typeof(MatchAssessmentRun).FullName!]);
        Callers(typeof(IMatchAssessmentRepository), nameof(IMatchAssessmentRepository.Add), Product).ShouldBe([typeof(MatchAssessmentRun).FullName!]);
        Callers(typeof(MatchAssessment), nameof(MatchAssessment.AddRow), Product).ShouldBe([typeof(MatchAssessmentRun).FullName!]);
        Callers(typeof(MatchAssessment), nameof(MatchAssessment.Create), Product).ShouldBe([typeof(MatchAssessmentRun).FullName!]);
    }

    [Fact]
    public void AC6_only_the_human_verdict_service_stores_a_human_verdict()
    {
        Callers(typeof(IMatchAssessmentRepository), nameof(IMatchAssessmentRepository.AddHumanVerdict), Product).ShouldBe([typeof(MatchHumanVerdicts).FullName!]);
        Callers(typeof(HumanVerdict), ".ctor", Product).ShouldBe([typeof(MatchHumanVerdicts).FullName!]);
    }

    [Fact]
    public void AC9_the_matrix_never_changes_an_application_s_stage()
    {
        NoSilentStageChangeTests.StageChangers("AnewHr.Application.Features.MatchAssessments").ShouldBeEmpty();
    }

    public static TheoryData<Type, string[]> Records => new()
    {
        { typeof(MatchAssessment), [nameof(MatchAssessment.Model), nameof(MatchAssessment.EngineVersion), nameof(MatchAssessment.ExplanationLanguage)] },
        { typeof(MatchAssessmentRow), [] },
        { typeof(HumanVerdict), [] },
        { typeof(HumanVerdictNote), [nameof(HumanVerdictNote.Note)] },
    };

    [Theory]
    [MemberData(nameof(Records))]
    public void AC9_a_match_record_cannot_be_altered_once_made_and_holds_no_other_text(Type record, string[] texts)
    {
        PropertyInfo[] properties = record.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is { IsPrivate: false }).Select(p => p.Name).ShouldBeEmpty(record.Name);
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBe(texts, ignoreOrder: true, customMessage: record.Name);
    }

    [Fact]
    public void AC9_the_evidence_holds_its_words_sealed_only()
    {
        typeof(MatchAssessmentEvidence).GetProperties().Where(p => p.PropertyType == typeof(string)).ShouldBeEmpty();
        typeof(MatchAssessmentEvidence).GetProperty(nameof(MatchAssessmentEvidence.Sealed))!.PropertyType.ShouldBe(typeof(byte[]));
    }

    [Fact]
    public void Self_test_the_scans_see_a_planted_sealer_store_and_human_verdict_writer()
    {
        Callers(typeof(IMatchEvidenceSealer), nameof(IMatchEvidenceSealer.Seal), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedEvidenceSealer"]);
        Callers(typeof(IMatchAssessmentRepository), nameof(IMatchAssessmentRepository.Add), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedAssessmentStore"]);
        Callers(typeof(IMatchAssessmentRepository), nameof(IMatchAssessmentRepository.AddHumanVerdict), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedAssessmentStore"]);
    }
}
