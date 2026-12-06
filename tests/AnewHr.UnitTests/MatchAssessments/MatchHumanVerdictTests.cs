using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.MatchAssessments.Commands.RecordHumanVerdict;
using AnewHr.Domain.CandidateEngine;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>Spec 0016, AC-6: a person's own verdict, kept apart from the engine's row, on the newest assessment only.</summary>
public sealed class MatchHumanVerdictTests
{
    private readonly MatchTestBed _bed = new();

    private static string Note(int length) => new('n', length);

    [Theory]
    [InlineData(MatchVerdict.Met, 10)]
    [InlineData(MatchVerdict.NotMet, 1000)]
    [InlineData(MatchVerdict.Uncertain, 500)]
    public async Task AC6_HR_records_each_verdict_apart_from_the_engine_s_row_which_stays_unchanged(MatchVerdict verdict, int noteLength)
    {
        Guid assessment = await _bed.AssessAsync();
        MatchAssessmentRow before = _bed.Store.Assessments.Single().Assessment.Rows[1];
        (MatchVerdict, MatchVerdict, int) engineRow = (before.EngineVerdict, before.ShownVerdict, before.PassagesDropped);
        byte[] evidenceBefore = [.. _bed.Store.Evidence[1].Sealed];

        Guid application = await _bed.Verdicts.RecordAsync(assessment, _bed.Criteria[1].Id, verdict, "  " + Note(noteLength) + "\n", MatchTestBed.Ct);

        application.ShouldBe(_bed.ApplicationId);
        (HumanVerdict recorded, HumanVerdictNote note, _) = _bed.Store.HumanVerdicts.ShouldHaveSingleItem();
        (recorded.AssessmentId, recorded.CriterionId, recorded.Verdict, recorded.ActorUserId, recorded.At).ShouldBe(
            (assessment, _bed.Criteria[1].Id, verdict, _bed.Hr.UserId!.Value, _bed.Engine.Time.GetUtcNow()));
        (note.VerdictId, note.Note).ShouldBe((recorded.Id, Note(noteLength)), "stored trimmed");
        MatchAssessmentRow after = _bed.Store.Assessments.Single().Assessment.Rows[1];
        (after.EngineVerdict, after.ShownVerdict, after.PassagesDropped).ShouldBe(engineRow);
        _bed.Store.Evidence[1].Sealed.ShouldBe(evidenceBefore);
        _bed.Store.Calls.ShouldContain("hold-evidence");
    }

    [Theory]
    [InlineData(null, 10, RecordHumanVerdictCommandValidator.VerdictRequired)]
    [InlineData(MatchVerdict.Met, 9, RecordHumanVerdictCommandValidator.NoteLength)]
    [InlineData(MatchVerdict.Met, 1001, RecordHumanVerdictCommandValidator.NoteLength)]
    public void AC6_a_missing_verdict_and_notes_of_9_and_1001_characters_are_refused(MatchVerdict? verdict, int noteLength, string code)
    {
        ValidationResult result = new RecordHumanVerdictCommandValidator().Validate(new RecordHumanVerdictCommand(Guid.NewGuid(), Guid.NewGuid(), verdict, Note(noteLength)));

        result.Errors.Select(e => e.ErrorMessage).ShouldBe([code]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void AC6_notes_of_10_and_1000_characters_after_trimming_pass_counted_in_code_points(int length)
    {
        string emoji = string.Concat(Enumerable.Repeat("😀", length));
        new RecordHumanVerdictCommandValidator().Validate(new RecordHumanVerdictCommand(Guid.NewGuid(), Guid.NewGuid(), MatchVerdict.Met, " " + emoji + " ")).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void AC6_a_verdict_outside_the_three_and_a_missing_note_are_refused()
    {
        new RecordHumanVerdictCommandValidator().Validate(new RecordHumanVerdictCommand(Guid.NewGuid(), Guid.NewGuid(), (MatchVerdict)9, Note(20))).Errors
            .Select(e => e.ErrorMessage).ShouldBe([RecordHumanVerdictCommandValidator.VerdictRequired]);
        new RecordHumanVerdictCommandValidator().Validate(new RecordHumanVerdictCommand(Guid.NewGuid(), Guid.NewGuid(), MatchVerdict.Met, null)).Errors
            .Select(e => e.ErrorMessage).ShouldBe([RecordHumanVerdictCommandValidator.NoteLength]);
    }

    [Fact]
    public async Task AC6_a_verdict_on_an_assessment_that_is_no_longer_the_newest_is_refused_as_changed_meanwhile()
    {
        Guid earlier = await _bed.AssessAsync();
        await _bed.AssessAsync();

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => _bed.Verdicts.RecordAsync(earlier, _bed.Criteria[0].Id, MatchVerdict.Met, Note(20), MatchTestBed.Ct));

        refused.Code.ShouldBe(ConflictException.MatchChanged);
        _bed.Store.HumanVerdicts.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_AC8_a_verdict_on_an_assessment_whose_evidence_was_deleted_is_refused_as_changed_meanwhile()
    {
        Guid assessment = await _bed.AssessAsync();
        _bed.Store.DeleteEvidenceOf(_bed.CvId);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => _bed.Verdicts.RecordAsync(assessment, _bed.Criteria[0].Id, MatchVerdict.Met, Note(20), MatchTestBed.Ct));

        refused.Code.ShouldBe(ConflictException.MatchChanged);
        _bed.Store.HumanVerdicts.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC8_after_the_retention_end_nothing_is_recorded()
    {
        Guid assessment = await _bed.AssessAsync();
        _bed.Subject = _bed.Subject with { RetentionEndsOn = _bed.Today.AddDays(-1) };

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => _bed.Verdicts.RecordAsync(assessment, _bed.Criteria[0].Id, MatchVerdict.Met, Note(20), MatchTestBed.Ct));

        refused.Code.ShouldBe(ConflictException.MatchRetentionEnded);
    }

    [Fact]
    public async Task S4_an_unknown_assessment_or_a_criterion_not_in_it_is_not_found()
    {
        Guid assessment = await _bed.AssessAsync();

        await Should.ThrowAsync<NotFoundException>(() => _bed.Verdicts.RecordAsync(Guid.NewGuid(), _bed.Criteria[0].Id, MatchVerdict.Met, Note(20), MatchTestBed.Ct));
        await Should.ThrowAsync<NotFoundException>(() => _bed.Verdicts.RecordAsync(assessment, Guid.NewGuid(), MatchVerdict.Met, Note(20), MatchTestBed.Ct));
        _bed.Store.InScope = false;
        await Should.ThrowAsync<NotFoundException>(() => _bed.Verdicts.RecordAsync(assessment, _bed.Criteria[0].Id, MatchVerdict.Met, Note(20), MatchTestBed.Ct));
        _bed.Store.HumanVerdicts.ShouldBeEmpty();
    }

    [Fact]
    public void AC9_the_command_s_text_form_holds_no_note()
    {
        new RecordHumanVerdictCommand(Guid.NewGuid(), Guid.NewGuid(), MatchVerdict.Met, "Distinctive note words").ToString().ShouldNotContain("Distinctive");
    }
}
