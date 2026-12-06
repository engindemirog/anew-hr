using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.AI;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-1, AC-2, AC-3, AC-4, AC-5 on the one write path (<see cref="SuggestQuestionsFlow"/>).</summary>
public sealed class SuggestQuestionsFlowTests
{
    private static JsonElement SentData(KitTestBed bed)
    {
        string user = bed.Match.Engine.Provider.Requests.Last().Messages.Single(m => m.Role == ChatRole.User).Text;
        string data = user[(user.IndexOf("<data>\n", StringComparison.Ordinal) + 7)..user.LastIndexOf("\n</data>", StringComparison.Ordinal)];
        return JsonDocument.Parse(data).RootElement.Clone();
    }

    [Theory]
    [InlineData(Role.HrSpecialist, "tr")]
    [InlineData(Role.HrManager, "en")]
    public async Task AC1_HR_asks_once_for_exactly_the_rows_seen_as_uncertain_and_the_run_is_stamped(Role role, string language)
    {
        var bed = new KitTestBed(role);
        bed.Match.Language = language;
        Guid assessment = await bed.AssessAsync();
        int auditBefore = bed.Match.Engine.Store.Entries.Count;

        Guid runId = await bed.SuggestAsync();

        JsonElement data = SentData(bed);
        data.GetProperty("criteria").EnumerateArray().Select(c => (c.GetProperty("number").GetInt32(), c.GetProperty("text").GetString()))
            .ShouldBe([(1, "5+ years of C#"), (2, "Team leadership")]);
        data.GetProperty("questionLanguage").GetString().ShouldBe(language);
        (InterviewQuestionRun run, _) = bed.Kits.Runs.ShouldHaveSingleItem();
        (run.Id, run.ApplicationId, run.AssessmentId, run.CvId, run.Model, run.EngineVersion, run.Language, run.RequestedByUserId, run.SetAsideByRules, run.SetAsideProtected)
            .ShouldBe((runId, bed.ApplicationId, assessment, bed.Match.CvId, "claude-opus-5-5", "1.4.0+0123abc/kit-1", language, bed.Actor.UserId!.Value, 0, 0));
        bed.Kits.Suggestions.Select(s => (s.CriterionId, s.Place)).ShouldBe([(bed.Criteria[0].Id, 1), (bed.Criteria[0].Id, 2), (bed.Criteria[1].Id, 3)]);
        bed.Kits.Texts.Select(t => t.CvId).Distinct().ShouldBe([bed.Match.CvId]);
        (AuditLogEntry _, AuditEngineDetail detail) = bed.Match.Engine.Store.Entries.Skip(auditBefore).ShouldHaveSingleItem();
        (detail.Purpose, detail.Outcome).ShouldBe((EnginePurpose.InterviewQuestions, EngineOutcome.Succeeded));
        bed.Match.Store.HumanVerdicts.Count.ShouldBe(2, "the matrix and human verdicts are unchanged");
        bed.Match.Store.Assessments.Count.ShouldBe(1);
        bed.Kits.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC3_the_sent_data_holds_each_row_s_explanation_and_passages_and_nothing_of_the_cv_beyond_them()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();

        await bed.SuggestAsync();

        JsonElement first = SentData(bed).GetProperty("criteria")[0];
        first.EnumerateObject().Select(p => p.Name).ShouldBe(["number", "text", "type", "note", "explanation", "evidence"]);
        (first.GetProperty("note").GetString(), first.GetProperty("explanation").GetString()).ShouldBe(("Experience section.", "The CV does not say how long C# was used in production."));
        first.GetProperty("evidence").EnumerateArray().Select(e => e.GetString()).ShouldBe(["Six years of C# and .NET in production."]);
        string raw = SentData(bed).GetRawText();
        raw.ShouldNotContain("A-0042");
        raw.ShouldNotContain("[NAME]");
        raw.ShouldNotContain("Senior backend developer");
        raw.ShouldNotContain("Team size alone says little", customMessage: "no human-verdict note");
        raw.ShouldNotContain("Production Kubernetes", customMessage: "no other row");
    }

    [Fact]
    public async Task AC2_kept_set_aside_and_counted_by_reason_and_an_answer_with_nothing_usable_is_stored()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();

        await bed.SuggestAsync("""
            {"suggestions":[
              {"criterionNumber":3,"question":"Which language did you use at work?","listenFor":"Names the language used."},
              {"criterionNumber":1,"question":"How old are you, and how long did you use C#?","listenFor":"Gives a number of years."},
              {"criterionNumber":2,"question":"Short?","listenFor":"Names the team size."}
            ]}
            """);

        (InterviewQuestionRun run, _) = bed.Kits.Runs.ShouldHaveSingleItem();
        (run.SetAsideByRules, run.SetAsideProtected).ShouldBe((2, 1));
        bed.Kits.Suggestions.ShouldBeEmpty();
        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        view.Run!.Kept.ShouldBe(0);
    }

    [Fact]
    public async Task L2_a_listed_word_in_the_criterion_s_note_does_not_let_the_suggestion_through()
    {
        // Spec Revision 1 (review round 1 L-2): only the criterion's own text exempts a listed word, never its note.
        var bed = new KitTestBed();
        bed.Match.Subject = bed.Match.Subject with
        {
            Criteria = [bed.Criteria[0] with { Note = "Never ask whether the candidate is married." }, .. bed.Criteria.Skip(1)],
        };
        await bed.AssessAsync();

        await bed.SuggestAsync("""
            {"suggestions":[
              {"criterionNumber":1,"question":"Are you married, and how long did you use C#?","listenFor":"Gives a number of years."}
            ]}
            """);

        (InterviewQuestionRun run, _) = bed.Kits.Runs.ShouldHaveSingleItem();
        (run.SetAsideByRules, run.SetAsideProtected).ShouldBe((0, 1));
        bed.Kits.Suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC2_a_schema_failure_is_asked_again_and_after_the_third_attempt_is_invalid_answer_with_nothing_stored()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Match.Answer("""{"questions":[]}""");
        bed.Match.Answer("not json");
        bed.Match.Answer("""{"suggestions":[{"criterionNumber":1,"question":"x"}]}""");

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Flow.SuggestAsync(bed.ApplicationId, KitTestBed.Ct));

        refused.Reason.ShouldBe(EngineUnavailableReason.InvalidAnswer);
        bed.Kits.Runs.ShouldBeEmpty();
        bed.Kits.Claims.ShouldBeEmpty();
    }

    public static TheoryData<string, Action<KitTestBed>> Refusals => new()
    {
        { ConflictException.KitArchived, bed => bed.Match.Subject = bed.Match.Subject with { Archived = true } },
        { ConflictException.KitRetentionEnded, bed => bed.Match.Subject = bed.Match.Subject with { RetentionEndsOn = bed.Today.AddDays(-1) } },
        { ConflictException.KitPositionNotOpen, bed => bed.Match.Subject = bed.Match.Subject with { PositionStatus = PositionStatus.Closed } },
        { ConflictException.KitNoAssessment, bed => bed.Match.Store.Assessments.Clear() },
        { ConflictException.KitEvidenceDeleted, bed => bed.Match.Store.DeleteEvidenceOf(bed.Match.CvId) },
        { ConflictException.KitNoUncertain, bed => bed.Match.Store.HumanVerdicts.Clear() },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task AC4_each_refusal_calls_nothing_and_records_nothing(string code, Action<KitTestBed> condition)
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        if (code == ConflictException.KitNoUncertain)
        {
            // Every row seen as not Uncertain: the engine-Uncertain rows 1 and 3 overruled by a person.
            foreach (MatchCriterion criterion in new[] { bed.Criteria[0], bed.Criteria[2] })
            {
                await bed.Match.Verdicts.RecordAsync(bed.Match.Store.Assessments.Single().Assessment.Id, criterion.Id, MatchVerdict.Met, "Confirmed by a reference.", KitTestBed.Ct);
            }

            bed.Match.Store.HumanVerdicts.RemoveAll(h => h.Verdict.CriterionId == bed.Criteria[1].Id);
        }
        else
        {
            condition(bed);
        }

        int requests = bed.Match.Engine.Provider.Requests.Count, entries = bed.Match.Engine.Store.Entries.Count;

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.SuggestAsync());

        refused.Code.ShouldBe(code);
        bed.Match.Engine.Provider.Requests.Count.ShouldBe(requests);
        bed.Match.Engine.Store.Entries.Count.ShouldBe(entries);
        bed.Kits.Runs.ShouldBeEmpty();
        bed.Kits.Calls.ShouldNotContain("claim");
    }

    [Fact]
    public async Task AC4_the_retention_end_day_itself_still_allows_it()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Match.Subject = bed.Match.Subject with { RetentionEndsOn = bed.Today };

        await bed.SuggestAsync();

        bed.Kits.Runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC4_a_second_request_while_one_runs_is_already_running_without_a_call()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Kits.Claims[bed.ApplicationId] = (Guid.NewGuid(), bed.Match.Engine.Time.GetUtcNow());
        int requests = bed.Match.Engine.Provider.Requests.Count;

        (await Should.ThrowAsync<ConflictException>(() => bed.SuggestAsync())).Code.ShouldBe(ConflictException.KitRunning);
        bed.Match.Engine.Provider.Requests.Count.ShouldBe(requests);
    }

    [Theory]
    [InlineData(EngineUnavailableReason.KeyRejected)]
    [InlineData(EngineUnavailableReason.ModelNotAvailable)]
    [InlineData(EngineUnavailableReason.Unreachable)]
    [InlineData(EngineUnavailableReason.RateLimited)]
    public async Task AC5_an_unavailable_engine_stores_nothing_keeps_the_earlier_list_and_appends_one_entry(EngineUnavailableReason reason)
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        int entries = bed.Match.Engine.Store.Entries.Count;
        bed.Match.Engine.Provider.Fail(reason);

        (await Should.ThrowAsync<EngineUnavailableException>(() => bed.Flow.SuggestAsync(bed.ApplicationId, KitTestBed.Ct))).Reason.ShouldBe(reason);

        bed.Kits.Runs.Count.ShouldBe(1);
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Criteria.Sum(c => c.Suggestions.Count).ShouldBe(3);
        bed.Match.Engine.Store.Entries.Count.ShouldBe(entries + 1);
        bed.Kits.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_leaving_the_screen_cancels_the_call_records_Cancelled_and_stores_nothing()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Match.Engine.Provider.Hang();
        using var leave = new CancellationTokenSource();

        Task asking = bed.Flow.SuggestAsync(bed.ApplicationId, leave.Token);
        await leave.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => asking);
        bed.Match.Engine.Store.Entries.Last().Detail.Outcome.ShouldBe(EngineOutcome.Cancelled);
        bed.Kits.Runs.ShouldBeEmpty();
        bed.Kits.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_asking_again_shows_the_new_answer_and_keeps_decided_suggestions_and_the_kit()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        await bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct);
        Guid older = bed.NewestSuggestions[1].Id;

        await bed.SuggestAsync("""{"suggestions":[{"criterionNumber":2,"question":"What did you change after a failed sprint?","listenFor":"Names one change and its effect."}]}""");

        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        view.Criteria.SelectMany(c => c.Suggestions).Select(s => s.Question).ShouldBe(["What did you change after a failed sprint?"]);
        view.KitCount.ShouldBe(1);
        bed.Kits.Suggestions.ShouldContain(s => s.Id == older, "replaced suggestions stay stored");
        view.Run!.FromEarlierAssessment.ShouldBeFalse();
    }

    [Fact]
    public async Task AC5_after_a_newer_assessment_the_older_answer_is_marked_from_an_earlier_assessment()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();

        await bed.Match.AssessAsync(KitTestBed.AssessmentAnswer);

        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Run!.FromEarlierAssessment.ShouldBeTrue();
    }

    [Fact]
    public async Task AC5_a_cv_replaced_during_the_call_is_changed_meanwhile_and_nothing_is_stored()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Match.Store.BeforeNextTransaction = () => bed.Match.Subject = bed.Match.Subject with { Cv = bed.Match.Subject.Cv! with { Id = Guid.NewGuid() } };

        (await Should.ThrowAsync<ConflictException>(() => bed.SuggestAsync())).Code.ShouldBe(ConflictException.KitChanged);
        bed.Kits.Runs.ShouldBeEmpty();
        bed.Kits.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC1_nothing_changes_a_stage_the_matrix_or_a_verdict()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        var before = (bed.Match.Subject, bed.Match.Store.Assessments.Count, bed.Match.Store.HumanVerdicts.Count, bed.Match.Store.Evidence.Count);

        await bed.SuggestAsync();

        (bed.Match.Subject, bed.Match.Store.Assessments.Count, bed.Match.Store.HumanVerdicts.Count, bed.Match.Store.Evidence.Count).ShouldBe(before);
    }
}
