using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.InterviewKits.Commands.SubmitScorecard;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>Spec 0018, AC-7: interview date bounds, notes, every criterion in order, replace with the earlier kept, refusals.</summary>
public sealed class InterviewScorecardTests
{
    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

    private static SubmitScorecardCommand Command(string date, params ScorecardFindingInput[] findings) => new(Guid.NewGuid(), date, null, findings);

    private static IEnumerable<string> Errors(SubmitScorecardCommand command) =>
        new SubmitScorecardCommandValidator(Clock).Validate(command).Errors.Select(e => e.ErrorMessage);

    private static ScorecardFindingInput F(string finding, string? note = null) => new(Guid.NewGuid(), finding, note);

    [Theory]
    [InlineData("2026-12-05", true)]
    [InlineData("2026-09-06", true)] // 90 days back
    [InlineData("2026-12-06", false)] // tomorrow
    [InlineData("2026-09-05", false)] // 91 days back
    [InlineData("05.12.2026", false)]
    public void AC7_the_interview_date_is_today_back_to_90_days(string date, bool valid)
    {
        Errors(Command(date, F("NotCovered"))).Contains(SubmitScorecardCommandValidator.Date).ShouldBe(!valid);
    }

    [Theory]
    [InlineData("Met", null, SubmitScorecardCommandValidator.NoteRequired)]
    [InlineData("NotMet", "   ", SubmitScorecardCommandValidator.NoteRequired)]
    [InlineData("Met", "123456789", SubmitScorecardCommandValidator.NoteLength)]
    [InlineData("Met", "1234567890", null)]
    [InlineData("StillUnclear", null, null)]
    [InlineData("NotCovered", null, null)]
    [InlineData("StillUnclear", "short", null)]
    [InlineData("Partly", null, SubmitScorecardCommandValidator.FindingRequired)]
    [InlineData("met", "1234567890", SubmitScorecardCommandValidator.FindingRequired)]
    public void AC7_a_met_or_not_met_finding_needs_a_note_of_10_to_1000(string finding, string? note, string? error)
    {
        IEnumerable<string> errors = Errors(Command("2026-12-05", F(finding, note)));
        if (error is null)
        {
            errors.ShouldBeEmpty();
        }
        else
        {
            errors.ShouldContain(error);
        }
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void AC7_a_note_is_at_most_1000_characters(int length, bool valid)
    {
        Errors(Command("2026-12-05", F("NotMet", new string('n', length)))).Any().ShouldBe(!valid);
        Errors(Command("2026-12-05", F("NotCovered", new string('n', length)))).Any().ShouldBe(!valid);
    }

    [Fact]
    public void AC7_findings_need_criteria_each_once()
    {
        Guid id = Guid.NewGuid();
        Errors(new SubmitScorecardCommand(Guid.NewGuid(), "2026-12-05", null, [new(id, "NotCovered", null), new(id, "Met", "Ten chars!!")])).ShouldContain(SubmitScorecardCommandValidator.Criteria);
        Errors(new SubmitScorecardCommand(Guid.NewGuid(), "2026-12-05", null, [])).ShouldContain(SubmitScorecardCommandValidator.Criteria);
        Errors(new SubmitScorecardCommand(Guid.NewGuid(), "2026-12-05", null, null)).ShouldContain(SubmitScorecardCommandValidator.Criteria);
    }

    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HiringManager)]
    public async Task AC7_a_person_submits_then_replaces_their_scorecard_and_the_first_stays_stored(Role role)
    {
        var bed = new KitTestBed(role);
        bed.Match.Staff.Names[bed.Actor.UserId!.Value] = "Ece Örnek";
        IReadOnlyList<KitTestBed.ScorecardFindingTemplate> findings =
        [
            new(bed.Criteria[0].Id, InterviewFinding.Met, "Owned two payment services for four years."),
            new(bed.Criteria[1].Id, InterviewFinding.StillUnclear, null),
            new(bed.Criteria[2].Id, InterviewFinding.NotMet, "Could not hold the interview in English."),
            new(bed.Criteria[3].Id, InterviewFinding.NotCovered, null),
        ];

        await bed.SubmitAsync(bed.Today, null, findings);
        InterviewKitView first = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        ScorecardSummaryView summary = first.Scorecards.ShouldHaveSingleItem();
        (summary.Author, summary.Mine, summary.InterviewDate, summary.Met, summary.NotMet, summary.StillUnclear, summary.NotCovered).ShouldBe(("Ece Örnek", true, bed.Today, 1, 1, 1, 1));
        first.MyScorecardId.ShouldBe(summary.Id);
        ScorecardView read = await bed.Reading.ScorecardAsync(summary.Id, KitTestBed.Ct);
        read.Blocks.Select(b => (b.Place, b.Finding, b.Note)).ShouldBe(
        [
            (1, InterviewFinding.Met, "Owned two payment services for four years."),
            (2, InterviewFinding.StillUnclear, null),
            (3, InterviewFinding.NotMet, "Could not hold the interview in English."),
            (4, InterviewFinding.NotCovered, null),
        ]);

        await bed.SubmitAsync(bed.Today.AddDays(-90), summary.Id, bed.AllNotCovered);

        InterviewKitView second = await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct);
        ScorecardSummaryView shown = second.Scorecards.ShouldHaveSingleItem();
        shown.NotCovered.ShouldBe(4);
        bed.Kits.Scorecards.Count.ShouldBe(2);
        bed.Kits.Scorecards[1].Scorecard.ReplacesId.ShouldBe(summary.Id);
        (await bed.Reading.ScorecardAsync(shown.Id, KitTestBed.Ct)).Blocks.ShouldAllBe(b => b.Finding == InterviewFinding.NotCovered);
        await Should.ThrowAsync<NotFoundException>(() => bed.Reading.ScorecardAsync(summary.Id, KitTestBed.Ct)); // stored, not shown: its history is B-123 (VERIFY r1 Info-3)
        bed.Match.Store.HumanVerdicts.ShouldBeEmpty("a scorecard never changes the matrix");
    }

    [Fact]
    public async Task AC7_a_replace_naming_another_scorecard_or_a_second_first_is_changed_meanwhile()
    {
        var bed = new KitTestBed();
        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);

        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitChanged);
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, Guid.NewGuid(), bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitChanged);
        bed.Kits.Scorecards.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC7_two_people_each_have_their_own_shown_scorecard()
    {
        var bed = new KitTestBed();
        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);
        bed.Actor = FakeCurrentUser.As(Role.HiringManager, bed.Actor.TenantId!.Value);

        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);

        (await bed.Reading.ViewAsync(bed.ApplicationId, KitTestBed.Ct)).Scorecards.Select(s => s.Mine).ShouldBe([true, false]);
    }

    [Fact]
    public async Task AC7_criteria_out_of_order_or_missing_are_changed_meanwhile()
    {
        var bed = new KitTestBed();
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, [.. bed.AllNotCovered.Reverse()]))).Code.ShouldBe(ConflictException.KitChanged);
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, [.. bed.AllNotCovered.Skip(1)]))).Code.ShouldBe(ConflictException.KitChanged);
    }

    [Fact]
    public async Task AC7_an_archived_application_or_a_passed_retention_end_is_refused()
    {
        var bed = new KitTestBed();
        bed.Match.Subject = bed.Match.Subject with { Archived = true };
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitArchived);
        bed.Match.Subject = bed.Match.Subject with { Archived = false, RetentionEndsOn = bed.Today.AddDays(-1) };
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitRetentionEnded);
        bed.Kits.Scorecards.ShouldBeEmpty();
    }

    [Fact]
    public async Task L3_an_archive_or_retention_end_committed_while_waiting_for_the_lock_is_refused()
    {
        // Review round 1 L-3: the subject is read after the application lock is granted, so its state is the committed one.
        var bed = new KitTestBed();
        bed.Kits.OnLock = () => bed.Match.Subject = bed.Match.Subject with { Archived = true };
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitArchived);
        bed.Kits.OnLock = () => bed.Match.Subject = bed.Match.Subject with { Archived = false, RetentionEndsOn = bed.Today.AddDays(-1) };
        (await Should.ThrowAsync<ConflictException>(() => bed.SubmitAsync(bed.Today, null, bed.AllNotCovered))).Code.ShouldBe(ConflictException.KitRetentionEnded);
        bed.Kits.Scorecards.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1)] // tomorrow
    [InlineData(-91)] // 91 days back
    public async Task L5_the_service_itself_refuses_an_interview_date_outside_today_back_to_90_days(int days)
    {
        // Review round 1 L-5: the rules hold in SubmitAsync too, not only in the command validator.
        var bed = new KitTestBed();
        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.SubmitAsync(bed.Today.AddDays(days), null, bed.AllNotCovered));
        refused.Errors.ShouldHaveSingleItem().Errors.ShouldBe([SubmitScorecardCommandValidator.Date]);
        bed.Kits.Scorecards.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(InterviewFinding.Met, null, SubmitScorecardCommandValidator.NoteRequired)]
    [InlineData(InterviewFinding.NotMet, "   ", SubmitScorecardCommandValidator.NoteRequired)]
    [InlineData(InterviewFinding.Met, "123456789", SubmitScorecardCommandValidator.NoteLength)]
    [InlineData(InterviewFinding.NotMet, " 123456789 ", SubmitScorecardCommandValidator.NoteLength)]
    public async Task L5_the_service_itself_refuses_a_met_or_not_met_finding_without_a_note_of_10_to_1000(InterviewFinding finding, string? note, string code)
    {
        var bed = new KitTestBed();
        IReadOnlyList<KitTestBed.ScorecardFindingTemplate> findings = [new(bed.Criteria[0].Id, finding, note), .. bed.AllNotCovered.Skip(1)];

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.SubmitAsync(bed.Today, null, findings));

        var error = refused.Errors.ShouldHaveSingleItem();
        error.Property.ShouldBe("Findings[0].Note");
        error.Errors.ShouldBe([code]);
        bed.Kits.Scorecards.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(InterviewFinding.NotMet)]
    [InlineData(InterviewFinding.NotCovered)]
    public async Task L5_the_service_itself_refuses_a_note_over_1000(InterviewFinding finding)
    {
        var bed = new KitTestBed();
        IReadOnlyList<KitTestBed.ScorecardFindingTemplate> findings = [.. bed.AllNotCovered.Take(3), new(bed.Criteria[3].Id, finding, new string('n', 1001))];

        ValidationException refused = await Should.ThrowAsync<ValidationException>(() => bed.SubmitAsync(bed.Today, null, findings));

        var error = refused.Errors.ShouldHaveSingleItem();
        error.Property.ShouldBe("Findings[3].Note");
        error.Errors.ShouldBe([SubmitScorecardCommandValidator.NoteLength]);
        bed.Kits.Scorecards.ShouldBeEmpty();
    }

    [Fact]
    public async Task L5_the_service_accepts_the_bounds()
    {
        var bed = new KitTestBed();
        await bed.SubmitAsync(bed.Today.AddDays(-90), null,
        [
            new(bed.Criteria[0].Id, InterviewFinding.Met, "1234567890"),
            new(bed.Criteria[1].Id, InterviewFinding.NotMet, new string('n', 1000)),
            new(bed.Criteria[2].Id, InterviewFinding.StillUnclear, "short"),
            new(bed.Criteria[3].Id, InterviewFinding.NotCovered, null),
        ]);
        bed.Kits.Scorecards.ShouldHaveSingleItem().Notes.Count.ShouldBe(3);
    }

    [Fact]
    public async Task AC7_a_closed_position_still_takes_scorecards()
    {
        var bed = new KitTestBed();
        bed.Match.Subject = bed.Match.Subject with { PositionStatus = Domain.Recruiting.PositionStatus.Closed };
        await bed.SubmitAsync(bed.Today, null, bed.AllNotCovered);
        bed.Kits.Scorecards.Count.ShouldBe(1);
    }
}
