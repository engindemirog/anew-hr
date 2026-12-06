using System.Reflection;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Domain.CandidateEngine;
using Shouldly;
using static AnewHr.ArchitectureTests.MatchAssessmentPromptTests;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0018, AC-6, AC-7 and AC-9 (S6): one write path each. Only <see cref="SuggestQuestionsFlow"/> seals suggestion words
/// and stores an answer; only <see cref="InterviewKitEditing"/> records a decision, a kit question or a removal; only
/// <see cref="InterviewScorecards"/> stores a scorecard; nothing in the feature changes an application's stage. The records
/// cannot be altered once made and hold no free text but the model, version and language tag (a run), the question and
/// listen-for line (a kit question) and the note (in its own row). Planted types prove each scan finds a stray writer.
/// </summary>
public sealed class InterviewKitWritePathTests
{
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.KitWriters";

    private static readonly string[] Product = ["AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI"];

    [Fact]
    public void AC9_only_the_flow_seals_suggestion_words_and_stores_an_answer()
    {
        Callers(typeof(IKitSuggestionSealer), nameof(IKitSuggestionSealer.Seal), Product).ShouldBe([typeof(SuggestQuestionsFlow).FullName!]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddRun), Product).ShouldBe([typeof(SuggestQuestionsFlow).FullName!]);
        Callers(typeof(InterviewQuestionRun), nameof(InterviewQuestionRun.Create), Product).ShouldBe([typeof(SuggestQuestionsFlow).FullName!]);
    }

    [Fact]
    public void AC6_only_the_kit_editing_records_decisions_kit_questions_and_removals()
    {
        string editing = typeof(InterviewKitEditing).FullName!;
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddDecision), Product).ShouldBe([editing]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddKitQuestion), Product).ShouldBe([editing]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddRemoval), Product).ShouldBe([editing]);
        Callers(typeof(InterviewKitQuestion), ".ctor", Product).ShouldBe([editing]);
        Callers(typeof(InterviewQuestionDecision), ".ctor", Product).ShouldBe([editing]);
    }

    [Fact]
    public void AC7_only_the_scorecard_service_stores_a_scorecard()
    {
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddScorecard), Product).ShouldBe([typeof(InterviewScorecards).FullName!]);
        Callers(typeof(InterviewScorecard), ".ctor", Product).ShouldBe([typeof(InterviewScorecards).FullName!]);
    }

    [Fact]
    public void AC7_the_interview_kit_never_changes_an_application_s_stage()
    {
        NoSilentStageChangeTests.StageChangers("AnewHr.Application.Features.InterviewKits").ShouldBeEmpty();
    }

    public static TheoryData<Type, string[]> Records => new()
    {
        { typeof(InterviewQuestionRun), [nameof(InterviewQuestionRun.Model), nameof(InterviewQuestionRun.EngineVersion), nameof(InterviewQuestionRun.Language)] },
        { typeof(InterviewQuestionSuggestion), [] },
        { typeof(InterviewQuestionDecision), [] },
        { typeof(InterviewKitQuestion), [nameof(InterviewKitQuestion.Question), nameof(InterviewKitQuestion.ListenFor)] },
        { typeof(InterviewKitQuestionRemoval), [] },
        { typeof(InterviewScorecard), [] },
        { typeof(ScorecardFinding), [] },
        { typeof(ScorecardNote), [nameof(ScorecardNote.Note)] },
    };

    [Theory]
    [MemberData(nameof(Records))]
    public void AC9_a_kit_record_cannot_be_altered_once_made_and_holds_no_other_text(Type record, string[] texts)
    {
        PropertyInfo[] properties = record.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is { IsPrivate: false }).Select(p => p.Name).ShouldBeEmpty(record.Name);
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBe(texts, ignoreOrder: true, customMessage: record.Name);
    }

    [Fact]
    public void AC9_a_suggestion_s_words_are_held_sealed_only()
    {
        typeof(InterviewQuestionSuggestionText).GetProperties().Where(p => p.PropertyType == typeof(string)).ShouldBeEmpty();
        typeof(InterviewQuestionSuggestionText).GetProperty(nameof(InterviewQuestionSuggestionText.Sealed))!.PropertyType.ShouldBe(typeof(byte[]));
    }

    [Fact]
    public void Self_test_the_scans_see_a_planted_sealer_and_kit_store()
    {
        Callers(typeof(IKitSuggestionSealer), nameof(IKitSuggestionSealer.Seal), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedKitSealer"]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddRun), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedKitStore"]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddDecision), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedKitStore"]);
        Callers(typeof(IInterviewKitRepository), nameof(IInterviewKitRepository.AddScorecard), "AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.PlantedKitStore"]);
    }
}
