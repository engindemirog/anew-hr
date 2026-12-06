using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-1, AC-4, AC-8: what each role reads; the Hiring Manager sees no suggestion; nothing after the retention end.</summary>
public sealed class InterviewKitReadingTests
{
    [Fact]
    public async Task AC1_HR_reads_every_criterion_in_order_with_its_verdict_as_seen_suggestions_and_the_stamp()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();

        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);

        view.CandidateBusinessId.ShouldBe("A-0042");
        view.Criteria.Select(c => (c.Place, c.Text, c.Verdict, c.Suggestions.Count)).ShouldBe(
        [
            (1, "5+ years of C#", (MatchVerdict?)MatchVerdict.Uncertain, 2),
            (2, "Team leadership", MatchVerdict.Uncertain, 1),
            (3, "Fluent English", MatchVerdict.Met, 0),
            (4, "Production Kubernetes", MatchVerdict.NotMet, 0),
        ]);
        (view.Run!.Model, view.Run.SuggestedBy, view.Run.Kept, view.Run.Undecided).ShouldBe(("claude-opus-5-5", "Deniz Örnek", 3, 3));
        view.Suggest.ShouldBe(new SuggestState(null, 2));
    }

    [Fact]
    public async Task AC4_the_suggest_state_names_the_first_failing_condition()
    {
        var bed = new KitTestBed();
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(KitRefusal.NoAssessment, 0));
        await bed.AssessAsync();
        bed.Match.Store.DeleteEvidenceOf(bed.Match.CvId);
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(KitRefusal.EvidenceDeleted, 0));
    }

    [Fact]
    public async Task AC4_F2_a_request_running_in_another_session_is_named_in_the_view_until_its_claim_ends_or_goes_stale()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        DateTimeOffset now = bed.Match.Engine.Time.GetUtcNow();
        bed.Kits.Claims[bed.ApplicationId] = (Guid.NewGuid(), now.AddMinutes(-1));

        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(KitRefusal.Running, 2));

        bed.Kits.Claims[bed.ApplicationId] = (Guid.NewGuid(), now - SuggestQuestionsFlow.ClaimLifetime - TimeSpan.FromSeconds(1));
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(null, 2), "a stale claim is free, as the request treats it");

        bed.Kits.Claims.Clear();
        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(null, 2));
    }

    [Fact]
    public async Task AC4_F2_a_condition_of_the_application_comes_before_a_running_request()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        bed.Kits.Claims[bed.ApplicationId] = (Guid.NewGuid(), bed.Match.Engine.Time.GetUtcNow());
        bed.Match.Store.DeleteEvidenceOf(bed.Match.CvId);

        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Suggest.ShouldBe(new SuggestState(KitRefusal.EvidenceDeleted, 0));
    }

    [Fact]
    public async Task AC8_the_Hiring_Manager_reads_the_kit_and_scorecards_without_suggestions_stamp_or_suggest_state()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        await bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct);
        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);
        bed.Actor = FakeCurrentUser.As(Role.HiringManager, bed.Actor.TenantId!.Value);

        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);

        (view.Suggest, view.Run).ShouldBe((null, null));
        view.Criteria.SelectMany(c => c.Suggestions).ShouldBeEmpty();
        view.KitCount.ShouldBe(1);
        view.Scorecards.ShouldHaveSingleItem().Mine.ShouldBeFalse();
    }

    [Fact]
    public async Task AC8_a_position_not_naming_the_Hiring_Manager_is_not_found()
    {
        var bed = new KitTestBed(Role.HiringManager);
        bed.Match.Store.InScope = false;

        await Should.ThrowAsync<NotFoundException>(() => bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct));
    }

    [Fact]
    public async Task AC8_after_the_retention_end_nothing_of_the_kit_suggestions_or_scorecards_is_returned()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        await bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct);
        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);
        Guid scorecard = bed.Kits.Scorecards.Single().Scorecard.Id;
        bed.Match.Subject = bed.Match.Subject with { RetentionEndsOn = bed.Today.AddDays(-1) };

        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);

        (view.RetentionEnded, view.Run, view.KitCount, view.MyScorecardId).ShouldBe((true, null, 0, null));
        view.Criteria.ShouldBeEmpty();
        view.Scorecards.ShouldBeEmpty();
        (await Should.ThrowAsync<ConflictException>(() => bed.Reading.ScorecardAsync(scorecard, KitTestBed.Ct))).Code.ShouldBe(ConflictException.KitRetentionEnded);
    }

    [Fact]
    public async Task AC9_suggestions_whose_words_went_with_the_cv_are_no_longer_shown_while_the_kit_stays()
    {
        var bed = new KitTestBed();
        await bed.AssessAsync();
        await bed.SuggestAsync();
        await bed.Editing.AcceptAsync(bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct);

        bed.Kits.DeleteTextsOf(bed.Match.CvId);

        InterviewKitView view = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        view.Criteria.SelectMany(c => c.Suggestions).ShouldBeEmpty();
        view.KitCount.ShouldBe(1);
        bed.Kits.Decisions.Count.ShouldBe(1);
        bed.Kits.Runs.Count.ShouldBe(1);
    }
}
