using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>Spec 0016, AC-1, AC-6, AC-8 on the reading side (<see cref="MatchAssessmentReading"/>).</summary>
public sealed class GetMatchAssessmentTests
{
    private readonly MatchTestBed _bed = new();

    private Task<MatchAssessmentView> ViewAsync() => _bed.Reading.ViewAsync(_bed.ApplicationId, MatchTestBed.Ct);

    [Fact]
    public async Task AC1_not_assessed_yet_shows_no_assessment_and_no_refusal()
    {
        MatchAssessmentView view = await ViewAsync();

        (view.ApplicationId, view.CandidateBusinessId, view.Unavailable, view.Assessment).ShouldBe((_bed.ApplicationId, "A-0042", (MatchRefusal?)null, (MatchAssessmentDetails?)null));
    }

    [Fact]
    public async Task AC4_the_view_names_why_it_cannot_be_assessed()
    {
        _bed.Subject = _bed.Subject with { Cv = null };

        (await ViewAsync()).Unavailable.ShouldBe(MatchRefusal.NoCv);
    }

    [Fact]
    public async Task AC4_the_view_names_an_archived_application_as_the_reason_it_cannot_be_assessed()
    {
        // VERIFY round 1, Info-1 (break B4): the view's own case for the Archived reason, not only the run's.
        _bed.Subject = _bed.Subject with { Archived = true };

        (await ViewAsync()).Unavailable.ShouldBe(MatchRefusal.Archived);
    }

    [Fact]
    public async Task AC1_the_assessment_shows_rows_in_order_with_passages_as_in_the_CV_their_page_the_summary_model_version_asker_and_time()
    {
        _bed.Staff.Names[_bed.Hr.UserId!.Value] = "Deniz Aksoy";
        Guid id = await _bed.AssessAsync();

        MatchAssessmentDetails details = (await ViewAsync()).Assessment.ShouldNotBeNull();

        (details.Id, details.Model, details.EngineVersion, details.EarlierEngineVersion, details.AssessedAt, details.AssessedBy, details.Evidence).ShouldBe(
            (id, "claude-opus-5-5", "1.4.0+0123abc/match-1", false, _bed.Engine.Time.GetUtcNow(), "Deniz Aksoy", MatchEvidenceState.Present));
        details.Summary.ShouldBe(new MatchSummaryView(1, 3, 1, 0));
        details.Rows.Select(r => (r.Place, r.CriterionText, r.CriterionType, r.Verdict, r.PassageNotFound, r.Explanation)).ShouldBe(
        [
            (1, "5+ years of C#", CriterionType.Required, MatchVerdict.Met, false, "Altı yıl C# deneyimi belirtilmiş."),
            (2, "Production Kubernetes", CriterionType.Required, MatchVerdict.NotMet, false, "Yalnızca temel Docker bilgisi var."),
            (3, "Fluent English", CriterionType.Preferred, MatchVerdict.Uncertain, false, "Sertifika beyanı yok; mülakatta sorulmalı."),
        ]);
        details.Rows[0].Passages.ShouldBe([new MatchPassageView("Six years of C# and .NET in production.", 1)]);
        details.Rows[1].Passages.ShouldBe([new MatchPassageView("Basic Docker knowledge.", 2)]);
        details.Rows[2].Passages.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC1_a_DOCX_passage_has_no_page()
    {
        _bed.Text.PagesNumbered = false;
        _bed.Text.Pages = [new Application.Features.CandidateCvs.MaskedCvPage(1, MatchTestBed.Page1 + "\n" + MatchTestBed.Page2)];

        await _bed.AssessAsync();

        (await ViewAsync()).Assessment!.Rows[0].Passages.ShouldBe([new MatchPassageView("Six years of C# and .NET in production.", null)]);
    }

    [Fact]
    public async Task AC6_the_newest_human_verdict_shows_beside_the_row_with_author_and_time_and_the_summary_counts_it_as_human()
    {
        _bed.Staff.Names[_bed.Hr.UserId!.Value] = "Deniz Aksoy";
        Guid id = await _bed.AssessAsync();
        await _bed.Verdicts.RecordAsync(id, _bed.Criteria[2].Id, MatchVerdict.NotMet, "Asked by phone: no certificate.", MatchTestBed.Ct);
        _bed.Engine.Time.Advance(TimeSpan.FromMinutes(5));
        await _bed.Verdicts.RecordAsync(id, _bed.Criteria[2].Id, MatchVerdict.Met, "Certificate shown in the interview.", MatchTestBed.Ct);

        MatchAssessmentDetails details = (await ViewAsync()).Assessment!;

        details.Rows[2].Verdict.ShouldBe(MatchVerdict.Uncertain, "the engine's verdict stays");
        details.Rows[2].HumanVerdict.ShouldBe(new HumanVerdictView(MatchVerdict.Met, "Certificate shown in the interview.", "Deniz Aksoy", _bed.Engine.Time.GetUtcNow()));
        details.Summary.ShouldBe(new MatchSummaryView(2, 3, 0, 1));
    }

    [Fact]
    public async Task AC6_assessing_again_shows_the_new_assessment_without_the_earlier_human_verdicts()
    {
        Guid earlier = await _bed.AssessAsync();
        await _bed.Verdicts.RecordAsync(earlier, _bed.Criteria[0].Id, MatchVerdict.NotMet, "Reference check disagreed.", MatchTestBed.Ct);

        Guid newer = await _bed.AssessAsync();

        MatchAssessmentDetails details = (await ViewAsync()).Assessment!;
        details.Id.ShouldBe(newer);
        details.Rows.ShouldAllBe(r => r.HumanVerdict == null);
        details.Summary!.ByPerson.ShouldBe(0);
        _bed.Store.HumanVerdicts.ShouldHaveSingleItem().Verdict.AssessmentId.ShouldBe(earlier, "kept with the earlier assessment");
    }

    [Fact]
    public async Task AC8_an_assessment_made_with_an_earlier_engine_version_is_marked()
    {
        await _bed.AssessAsync();
        _bed.ProductVersion.Version = "1.5.0+4567def";

        (await ViewAsync()).Assessment!.ShouldSatisfyAllConditions(
            d => d.EarlierEngineVersion.ShouldBeTrue(),
            d => d.Rows.Count.ShouldBe(3, "still shown"));
    }

    [Fact]
    public async Task AC8_once_the_CV_it_read_is_replaced_no_verdict_passage_or_explanation_is_shown()
    {
        await _bed.AssessAsync();
        _bed.Store.DeleteEvidenceOf(_bed.CvId);
        _bed.Subject = _bed.Subject with { Cv = new MatchSubjectCv(Guid.NewGuid(), CvFormat.Docx, CvTextState.TextRead) };

        MatchAssessmentView view = await ViewAsync();

        (view.Assessment!.Evidence, view.Assessment.Summary, view.Assessment.Rows.Count, view.Unavailable).ShouldBe((MatchEvidenceState.CvReplaced, (MatchSummaryView?)null, 0, (MatchRefusal?)null));
    }

    [Fact]
    public async Task AC8_once_the_CV_it_read_is_removed_the_card_says_so_and_names_why_it_cannot_be_assessed()
    {
        await _bed.AssessAsync();
        _bed.Store.DeleteEvidenceOf(_bed.CvId);
        _bed.Subject = _bed.Subject with { Cv = null };

        MatchAssessmentView view = await ViewAsync();

        (view.Assessment!.Evidence, view.Assessment.Rows.Count, view.Unavailable).ShouldBe((MatchEvidenceState.CvRemoved, 0, (MatchRefusal?)MatchRefusal.NoCv));
    }

    [Fact]
    public async Task AC8_after_the_retention_end_no_verdict_passage_or_explanation_is_shown()
    {
        await _bed.AssessAsync();
        _bed.Subject = _bed.Subject with { RetentionEndsOn = _bed.Today.AddDays(-1) };

        MatchAssessmentDetails details = (await ViewAsync()).Assessment!;

        (details.Evidence, details.Summary, details.Rows.Count).ShouldBe((MatchEvidenceState.RetentionEnded, (MatchSummaryView?)null, 0));
    }

    [Fact]
    public async Task AC9_evidence_that_does_not_open_is_an_error_never_other_words()
    {
        await _bed.AssessAsync();
        byte[] altered = _bed.Store.Evidence[0].Sealed;
        altered[^1] ^= 0x01;

        await Should.ThrowAsync<MatchEvidenceUnreadableException>(ViewAsync);
    }

    [Fact]
    public async Task S4_an_application_outside_the_scope_is_not_found()
    {
        _bed.Store.InScope = false;

        await Should.ThrowAsync<NotFoundException>(ViewAsync);
    }
}
