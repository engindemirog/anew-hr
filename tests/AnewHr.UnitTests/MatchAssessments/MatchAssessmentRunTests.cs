using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>Spec 0016, AC-1, AC-2, AC-4, AC-5 on the write path (<see cref="MatchAssessmentRun"/>).</summary>
public sealed class MatchAssessmentRunTests
{
    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC1_HR_assesses_one_row_per_criterion_in_order_stamped_with_the_cv_criteria_model_version_language_and_asker(Role role)
    {
        var bed = new MatchTestBed(role);

        Guid id = await bed.AssessAsync();

        (MatchAssessment stored, _) = bed.Store.Assessments.ShouldHaveSingleItem();
        stored.Id.ShouldBe(id);
        (stored.ApplicationId, stored.CvId, stored.CriteriaRevision, stored.Model, stored.EngineVersion, stored.ExplanationLanguage, stored.RequestedByUserId, stored.RequestedAt)
            .ShouldBe((bed.ApplicationId, bed.CvId, 3, "claude-opus-5-5", "1.4.0+0123abc/match-1", "tr", bed.Hr.UserId!.Value, bed.Engine.Time.GetUtcNow()));
        stored.Rows.Select(r => (r.CriterionId, r.Place, r.EngineVerdict, r.ShownVerdict, r.PassagesDropped)).ShouldBe(
        [
            (bed.Criteria[0].Id, 1, MatchVerdict.Met, MatchVerdict.Met, 0),
            (bed.Criteria[1].Id, 2, MatchVerdict.NotMet, MatchVerdict.NotMet, 0),
            (bed.Criteria[2].Id, 3, MatchVerdict.Uncertain, MatchVerdict.Uncertain, 0),
        ]);
        bed.Store.Evidence.Select(e => (e.CriterionId, e.CvId)).ShouldBe(bed.Criteria.Select(c => (c.Id, bed.CvId)));
        (AuditLogEntry entry, AuditEngineDetail detail) = bed.Engine.Store.Entries.ShouldHaveSingleItem();
        (entry.Action, detail.Purpose, detail.Outcome).ShouldBe((AuditAction.EngineCalled, EnginePurpose.MatchAssessment, EngineOutcome.Succeeded));
        bed.Store.Claims.ShouldBeEmpty("the claim is released");
    }

    [Fact]
    public async Task AC1_AC9_the_stored_evidence_is_sealed_and_opens_to_the_explanation_and_the_passages_as_in_the_CV()
    {
        var bed = new MatchTestBed();

        Guid id = await bed.AssessAsync();

        MatchAssessmentEvidence first = bed.Store.Evidence[0];
        System.Text.Encoding.UTF8.GetString(first.Sealed).ShouldNotContain("Six years");
        MatchEvidence opened = MatchEvidenceDocument.Deserialize(bed.Sealer.Open(first.Sealed, new MatchEvidenceBinding(bed.Hr.TenantId!.Value, id, bed.Criteria[0].Id)));
        opened.ShouldBe(new MatchEvidence("Altı yıl C# deneyimi belirtilmiş.", [new AcceptedPassage("Six years of C# and .NET in production.", 1)]), new MatchEvidenceComparer());
    }

    [Fact]
    public async Task AC2_an_invented_passage_leaves_met_and_not_met_shown_uncertain_while_the_engine_verdict_is_kept()
    {
        var bed = new MatchTestBed();

        await bed.AssessAsync("""
            {"rows":[
              {"criterionNumber":1,"verdict":"met","explanation":"x","passages":["Seven years of C# and .NET in production."]},
              {"criterionNumber":2,"verdict":"notMet","explanation":"y","passages":["engineers. Basic Docker knowledge."]},
              {"criterionNumber":3,"verdict":"uncertain","explanation":"z","passages":[]}
            ]}
            """);

        bed.Store.Assessments.Single().Assessment.Rows.Select(r => (r.EngineVerdict, r.ShownVerdict, r.PassageNotFound, r.PassagesDropped)).ShouldBe(
        [
            (MatchVerdict.Met, MatchVerdict.Uncertain, true, 1),
            (MatchVerdict.NotMet, MatchVerdict.Uncertain, true, 1),
            (MatchVerdict.Uncertain, MatchVerdict.Uncertain, false, 0),
        ]);
    }

    [Fact]
    public async Task AC2_an_answer_missing_a_criterion_three_times_is_invalid_and_stores_nothing()
    {
        var bed = new MatchTestBed();
        const string missing = """{"rows":[{"criterionNumber":1,"verdict":"met","explanation":"x","passages":[]}]}""";
        bed.Answer(missing);
        bed.Answer(missing);
        bed.Answer(missing);

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Reason.ShouldBe(EngineUnavailableReason.InvalidAnswer);
        bed.Store.Assessments.ShouldBeEmpty();
        bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)3);
    }

    /// <summary>
    /// Row 3's explanation repeats six words of page 1 ("six years of c and net") that none of row 3's passages holds
    /// (AC-7, triage round 1b, M-2-R).
    /// </summary>
    private const string QuotingOutside = """
        {"rows":[
          {"criterionNumber":1,"verdict":"met","explanation":"Altı yıl C# deneyimi belirtilmiş.","passages":["Six years of C# and .NET in production."]},
          {"criterionNumber":2,"verdict":"notMet","explanation":"Yalnızca temel Docker bilgisi var.","passages":["Basic Docker knowledge."]},
          {"criterionNumber":3,"verdict":"uncertain","explanation":"Says six years of C# and .NET, nothing on English.","passages":[]}
        ]}
        """;

    [Fact]
    public async Task AC7_an_explanation_quoting_the_CV_outside_its_passages_is_asked_again_and_only_the_clean_answer_is_stored()
    {
        var bed = new MatchTestBed();
        bed.Answer(QuotingOutside);

        Guid id = await bed.AssessAsync();

        bed.Engine.Provider.Requests.Count.ShouldBe(2);
        bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)2);
        bed.Store.Assessments.ShouldHaveSingleItem().Assessment.Id.ShouldBe(id);
        MatchEvidence third = MatchEvidenceDocument.Deserialize(bed.Sealer.Open(bed.Store.Evidence[2].Sealed, new MatchEvidenceBinding(bed.Hr.TenantId!.Value, id, bed.Criteria[2].Id)));
        third.Explanation.ShouldBe("Sertifika beyanı yok; mülakatta sorulmalı.");
    }

    [Fact]
    public async Task AC7_three_answers_quoting_the_CV_outside_their_passages_are_an_invalid_answer_that_stores_nothing()
    {
        var bed = new MatchTestBed();
        bed.Answer(QuotingOutside);
        bed.Answer(QuotingOutside);
        bed.Answer(QuotingOutside);

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Reason.ShouldBe(EngineUnavailableReason.InvalidAnswer);
        bed.Store.Assessments.ShouldBeEmpty();
        bed.Store.Evidence.ShouldBeEmpty();
        bed.Store.Claims.ShouldBeEmpty("the claim is released");
        AuditEngineDetail detail = bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts).ShouldBe((EngineOutcome.InvalidAnswer, (short)3));
    }

    /// <summary>Row 3's explanation quotes nothing but holds a zero-width space (review round 4, M-1): not a valid answer.</summary>
    private const string ZeroWidthSpace = """
        {"rows":[
          {"criterionNumber":1,"verdict":"met","explanation":"Altı yıl C# deneyimi belirtilmiş.","passages":["Six years of C# and .NET in production."]},
          {"criterionNumber":2,"verdict":"notMet","explanation":"Yalnızca temel Docker bilgisi var.","passages":["Basic Docker knowledge."]},
          {"criterionNumber":3,"verdict":"uncertain","explanation":"Sertifika\u200B beyanı yok; mülakatta sorulmalı.","passages":[]}
        ]}
        """;

    [Fact]
    public async Task AC7_an_explanation_holding_a_zero_width_space_is_asked_again_and_only_the_clean_answer_is_stored()
    {
        var bed = new MatchTestBed();
        bed.Answer(ZeroWidthSpace);

        Guid id = await bed.AssessAsync();

        bed.Engine.Provider.Requests.Count.ShouldBe(2);
        bed.Store.Assessments.ShouldHaveSingleItem().Assessment.Id.ShouldBe(id);
        MatchEvidence third = MatchEvidenceDocument.Deserialize(bed.Sealer.Open(bed.Store.Evidence[2].Sealed, new MatchEvidenceBinding(bed.Hr.TenantId!.Value, id, bed.Criteria[2].Id)));
        third.Explanation.ShouldBe("Sertifika beyanı yok; mülakatta sorulmalı.");
    }

    [Fact]
    public async Task AC7_three_answers_holding_a_zero_width_space_are_an_invalid_answer_that_stores_nothing()
    {
        var bed = new MatchTestBed();
        bed.Answer(ZeroWidthSpace);
        bed.Answer(ZeroWidthSpace);
        bed.Answer(ZeroWidthSpace);

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Reason.ShouldBe(EngineUnavailableReason.InvalidAnswer);
        bed.Store.Assessments.ShouldBeEmpty();
        bed.Store.Evidence.ShouldBeEmpty();
        AuditEngineDetail detail = bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts).ShouldBe((EngineOutcome.InvalidAnswer, (short)3));
    }

    public static TheoryData<string, Func<MatchSubject, DateOnly, MatchSubject>, string> Refusals => new()
    {
        { "archived", (s, _) => s with { Archived = true }, ConflictException.MatchArchived },
        { "retention ended yesterday", (s, today) => s with { RetentionEndsOn = today.AddDays(-1) }, ConflictException.MatchRetentionEnded },
        { "closed position", (s, _) => s with { PositionStatus = PositionStatus.Closed }, ConflictException.MatchPositionNotOpen },
        { "draft position", (s, _) => s with { PositionStatus = PositionStatus.Draft }, ConflictException.MatchPositionNotOpen },
        { "no criteria", (s, _) => s with { Criteria = [] }, ConflictException.MatchNoCriteria },
        { "no CV", (s, _) => s with { Cv = null }, ConflictException.MatchNoCv },
        { "no text found", (s, _) => s with { Cv = s.Cv! with { TextState = CvTextState.NoTextFound } }, ConflictException.MatchNoText },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task AC4_each_refusal_calls_no_engine_records_nothing_and_takes_no_claim(string kind, Func<MatchSubject, DateOnly, MatchSubject> change, string code)
    {
        var bed = new MatchTestBed();
        bed.Subject = change(bed.Subject, bed.Today);
        bed.Answer(MatchTestBed.TypicalAnswer);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Code.ShouldBe(code, kind);
        bed.Engine.Provider.Requests.ShouldBeEmpty(kind);
        bed.Engine.Store.Entries.ShouldBeEmpty(kind);
        bed.Store.Assessments.ShouldBeEmpty(kind);
        bed.Store.Calls.ShouldNotContain("claim", kind);
        bed.Text.Reads.ShouldBe(0, kind);
    }

    [Fact]
    public async Task AC4_the_retention_end_day_itself_still_allows_an_assessment()
    {
        var bed = new MatchTestBed();
        bed.Subject = bed.Subject with { RetentionEndsOn = bed.Today };

        await bed.AssessAsync();

        bed.Store.Assessments.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AC4_a_second_request_while_one_runs_is_refused_as_already_running_without_a_call()
    {
        var bed = new MatchTestBed();
        bed.Store.Claims[bed.ApplicationId] = (Guid.NewGuid(), bed.Engine.Time.GetUtcNow().AddMinutes(-1));
        bed.Answer(MatchTestBed.TypicalAnswer);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Code.ShouldBe(ConflictException.MatchRunning);
        bed.Engine.Provider.Requests.ShouldBeEmpty();
        bed.Engine.Store.Entries.ShouldBeEmpty();
        bed.Store.Claims.ShouldContainKey(bed.ApplicationId, "the other run's claim stays");
    }

    [Fact]
    public async Task AC4_a_claim_older_than_eight_minutes_counts_as_free_after_a_crash()
    {
        var bed = new MatchTestBed();
        bed.Store.Claims[bed.ApplicationId] = (Guid.NewGuid(), bed.Engine.Time.GetUtcNow() - MatchAssessmentRun.ClaimLifetime - TimeSpan.FromSeconds(1));

        await bed.AssessAsync();

        bed.Store.Assessments.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(EngineUnavailableReason.KeyRejected, EngineOutcome.KeyRejected)]
    [InlineData(EngineUnavailableReason.ModelNotAvailable, EngineOutcome.ModelNotAvailable)]
    [InlineData(EngineUnavailableReason.Unreachable, EngineOutcome.Unreachable)]
    [InlineData(EngineUnavailableReason.RateLimited, EngineOutcome.RateLimited)]
    [InlineData(EngineUnavailableReason.TimeLimit, EngineOutcome.TimeLimit)]
    public async Task AC5_an_unavailable_engine_stores_nothing_keeps_the_earlier_assessment_and_appends_one_entry(EngineUnavailableReason reason, EngineOutcome outcome)
    {
        var bed = new MatchTestBed();
        Guid earlier = await bed.AssessAsync();
        bed.Engine.Provider.Fail(reason);

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Reason.ShouldBe(reason);
        bed.Store.Assessments.ShouldHaveSingleItem().Assessment.Id.ShouldBe(earlier);
        (await bed.Store.NewestAsync(bed.ApplicationId, MatchTestBed.Ct))!.Id.ShouldBe(earlier);
        bed.Engine.Store.Entries.Count.ShouldBe(2);
        bed.Engine.Store.Entries[1].Detail.Outcome.ShouldBe(outcome);
        bed.Store.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_an_attempt_past_the_gateway_s_120_seconds_is_time_limit_stores_nothing_and_releases_the_claim()
    {
        var bed = new MatchTestBed();
        Guid earlier = await bed.AssessAsync();
        bed.Engine.Provider.Hang();

        Task<Guid> running = bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct);
        for (int wait = 0; bed.Engine.Provider.Requests.Count < 2 && wait < 500; wait++)
        {
            await Task.Delay(10, MatchTestBed.Ct); // until the hanging attempt has started its 120-second limit
        }

        running.IsCompleted.ShouldBeFalse();
        bed.Engine.Time.Advance(EngineGateway.AttemptLimit);
        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => running);

        refused.Reason.ShouldBe(EngineUnavailableReason.TimeLimit);
        bed.Store.Assessments.ShouldHaveSingleItem().Assessment.Id.ShouldBe(earlier);
        bed.Engine.Store.Entries[1].Detail.Outcome.ShouldBe(EngineOutcome.TimeLimit);
        bed.Store.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_not_configured_reaches_no_provider_stores_nothing_and_is_recorded()
    {
        var bed = new MatchTestBed();
        bed.Engine.Store.CurrentUser = bed.Engine.AdminB; // nothing stored for organization B: read as B's request
        bed.Hr = FakeCurrentUser.As(Role.HrSpecialist, bed.Engine.AdminB.TenantId);
        bed.Engine.Actor = bed.Hr;

        EngineUnavailableException refused = await Should.ThrowAsync<EngineUnavailableException>(() => bed.Run.AssessAsync(bed.ApplicationId, MatchTestBed.Ct));

        refused.Reason.ShouldBe(EngineUnavailableReason.NotConfigured);
        bed.Engine.Provider.Requests.ShouldBeEmpty();
        bed.Store.Assessments.ShouldBeEmpty();
        bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail.Outcome.ShouldBe(EngineOutcome.NotConfigured);
    }

    [Fact]
    public async Task AC5_leaving_the_screen_records_cancelled_stores_nothing_and_releases_the_claim()
    {
        var bed = new MatchTestBed();
        bed.Engine.Provider.Hang();
        using var leaving = new CancellationTokenSource();

        Task run = bed.Run.AssessAsync(bed.ApplicationId, leaving.Token);
        await leaving.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => run);
        bed.Store.Assessments.ShouldBeEmpty();
        bed.Engine.Store.Entries.ShouldHaveSingleItem().Detail.Outcome.ShouldBe(EngineOutcome.Cancelled);
        bed.Store.Claims.ShouldBeEmpty();
    }

    public static TheoryData<string, Func<MatchTestBed, MatchSubject>> ChangesDuringTheCall => new()
    {
        { "CV replaced", b => b.Subject with { Cv = new MatchSubjectCv(Guid.NewGuid(), CvFormat.Pdf, CvTextState.TextRead) } },
        { "CV removed", b => b.Subject with { Cv = null } },
        { "archived", b => b.Subject with { Archived = true } },
        { "position closed", b => b.Subject with { PositionStatus = PositionStatus.Closed } },
        { "criteria revised", b => b.Subject with { CriteriaRevision = 4 } },
    };

    [Theory]
    [MemberData(nameof(ChangesDuringTheCall))]
    public async Task AC8_a_change_during_the_call_stores_nothing_and_answers_changed_meanwhile(string kind, Func<MatchTestBed, MatchSubject> change)
    {
        var bed = new MatchTestBed();
        bed.Store.BeforeNextTransaction = () => bed.Subject = change(bed);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.AssessAsync());

        refused.Code.ShouldBe(ConflictException.MatchChanged, kind);
        bed.Store.Assessments.ShouldBeEmpty(kind);
        bed.Engine.Store.Entries.ShouldHaveSingleItem(kind).Detail.Outcome.ShouldBe(EngineOutcome.Succeeded, "the paid call stays on the audit log");
        bed.Store.Claims.ShouldBeEmpty(kind);
    }

    [Fact]
    public async Task AC8_a_CV_replaced_before_its_text_is_read_answers_changed_meanwhile_without_a_call()
    {
        var bed = new MatchTestBed();
        bed.Text.Changed = true;

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.AssessAsync());

        refused.Code.ShouldBe(ConflictException.MatchChanged);
        bed.Engine.Provider.Requests.ShouldBeEmpty();
        bed.Store.Claims.ShouldBeEmpty();
    }

    [Fact]
    public async Task S2_a_Hiring_Manager_s_scope_or_another_organization_finds_nothing()
    {
        var bed = new MatchTestBed();
        bed.Store.InScope = false;

        await Should.ThrowAsync<NotFoundException>(() => bed.AssessAsync());

        bed.Engine.Provider.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC3_the_engine_receives_the_masked_pages_the_criteria_and_the_asker_s_language()
    {
        var bed = new MatchTestBed { Language = "en" };

        await bed.AssessAsync();

        string user = bed.Engine.Provider.Requests.ShouldHaveSingleItem().Messages[1].Text;
        user.ShouldContain("Six years of C#");
        user.ShouldContain("\"explanationLanguage\":\"en\"");
        user.ShouldNotContain("A-0042");
        bed.Store.Assessments.Single().Assessment.ExplanationLanguage.ShouldBe("en");
    }

    private sealed class MatchEvidenceComparer : IEqualityComparer<MatchEvidence>
    {
        public bool Equals(MatchEvidence? x, MatchEvidence? y) => x is not null && y is not null && x.Explanation == y.Explanation && x.Passages.SequenceEqual(y.Passages);

        public int GetHashCode(MatchEvidence obj) => obj.Explanation.GetHashCode(StringComparison.Ordinal);
    }
}
