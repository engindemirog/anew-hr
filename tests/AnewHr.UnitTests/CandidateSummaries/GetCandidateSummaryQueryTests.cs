using System.Text.Encodings.Web;
using System.Text.Json;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.CandidateSummaries;
using AnewHr.Application.Features.CandidateSummaries.Queries.GetCandidateSummary;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.InterviewKits;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.CandidateSummaries;

/// <summary>
/// Spec 0019, AC-1, AC-3, AC-4, AC-5 on the reading side (<see cref="CandidateSummaryReading"/>), over spec 0018's test bed:
/// the summary reads the card through spec 0016's own reading and the kit and scorecards through spec 0018's repository, so
/// a block is held to the card here. Synthetic people only.
/// </summary>
public sealed class GetCandidateSummaryQueryTests
{
    private const string ReplacedNote = "First version of the note, later replaced.";

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly KitTestBed _bed = new();

    public GetCandidateSummaryQueryTests()
    {
        _bed.Match.Store.Position = new MatchPosition(_bed.Match.Subject.PositionId, "POZ-2026-001", "Backend Developer", _bed.Criteria);
        _bed.Match.Store.Columns.Add(new MatchColumnSubject(_bed.Match.Subject, ApplicationStage.Interview, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
    }

    private Guid Tenant => _bed.Actor.TenantId!.Value;

    private CandidateSummaryReading Reading => new(new PositionVisibility(_bed.Actor), _bed.Match.Store, _bed.Match.Reading, _bed.Kits, _bed.Match.Staff, _bed.Match.Engine.Time);

    private Task<CandidateSummaryView> ReadAsync() => new GetCandidateSummaryQueryHandler(Reading).Handle(new GetCandidateSummaryQuery(_bed.ApplicationId), KitTestBed.Ct);

    private IReadOnlyList<KitTestBed.ScorecardFindingTemplate> Findings(params (InterviewFinding Finding, string? Note)[] perCriterion) =>
        [.. _bed.Criteria.Select((c, i) => new KitTestBed.ScorecardFindingTemplate(c.Id, perCriterion[i].Finding, perCriterion[i].Note))];

    /// <summary>Submits a scorecard as another staff member, then returns to the earlier actor.</summary>
    private async Task<Guid> SubmitAsAsync(FakeCurrentUser person, string name, IReadOnlyList<KitTestBed.ScorecardFindingTemplate> findings, Guid? replaces = null)
    {
        FakeCurrentUser before = _bed.Actor;
        _bed.Actor = person;
        _bed.Match.Staff.Names[person.UserId!.Value] = name;
        try
        {
            await _bed.SubmitAsync(_bed.Today, replaces, findings);
            return _bed.Kits.Scorecards.Last().Scorecard.Id;
        }
        finally
        {
            _bed.Actor = before;
        }
    }

    /// <summary>
    /// AC-1's case: assessed with human verdicts (spec 0018's bed), one suggestion accepted and two left undecided, a human
    /// question, and two interviewers' scorecards — the first replaced once.
    /// </summary>
    private async Task<(FakeCurrentUser Ayse, FakeCurrentUser Mert)> SeedAc1Async()
    {
        await _bed.AssessAsync();
        await _bed.SuggestAsync();
        await _bed.Editing.AcceptAsync(_bed.NewestSuggestions[0].Id, null, null, KitTestBed.Ct);
        await _bed.Editing.AddAsync(_bed.ApplicationId, _bed.Criteria[3].Id, "Which clusters did you run in production?", null, KitTestBed.Ct);
        FakeCurrentUser ayse = FakeCurrentUser.As(Role.HrSpecialist, Tenant);
        FakeCurrentUser mert = FakeCurrentUser.As(Role.HiringManager, Tenant);
        Guid first = await SubmitAsAsync(ayse, "Ayşe Örnek", Findings((InterviewFinding.Met, ReplacedNote), (InterviewFinding.NotCovered, null), (InterviewFinding.NotCovered, null), (InterviewFinding.NotCovered, null)));
        await SubmitAsAsync(
            ayse, "Ayşe Örnek",
            Findings((InterviewFinding.StillUnclear, "Could not name a service owned."), (InterviewFinding.Met, "Led four engineers for two years."), (InterviewFinding.NotCovered, null), (InterviewFinding.NotCovered, null)),
            first);
        await SubmitAsAsync(
            mert, "Mert Deneme",
            Findings((InterviewFinding.StillUnclear, null), (InterviewFinding.NotMet, "No example of leading people was given."), (InterviewFinding.Met, "Held the interview in English."), (InterviewFinding.NotMet, "Only used a local cluster.")));
        return (ayse, mert);
    }

    [Fact]
    public async Task AC1_the_summary_lists_the_criteria_Must_have_first_each_block_as_the_card_shows_it_with_the_kit_and_shown_findings()
    {
        await SeedAc1Async();

        CandidateSummaryView view = await ReadAsync();

        (view.State, view.CandidateBusinessId, view.Stage, view.PositionBusinessId, view.PositionTitle).ShouldBe((CandidateSummaryState.Shown, "A-0042", ApplicationStage.Interview, "POZ-2026-001", "Backend Developer"));
        view.PreparedAt.ShouldBe(_bed.Match.Engine.Time.GetUtcNow());
        view.Blocks.Select(b => b.Text).ShouldBe(["5+ years of C#", "Team leadership", "Production Kubernetes", "Fluent English"]);

        MatchAssessmentView card = await _bed.Match.Reading.ViewAsync(_bed.ApplicationId, KitTestBed.Ct);
        foreach (SummaryBlockView block in view.Blocks)
        {
            JsonSerializer.Serialize(block.Evidence, Json).ShouldBe(JsonSerializer.Serialize(ComparisonCells.Of(card.Assessment!.Rows.Single(r => r.CriterionId == block.CriterionId)), Json), block.Text);
        }

        view.Glance!.Assessment.ShouldBe(card.Assessment!.Summary);
        view.Blocks[0].Questions.Select(q => q.Question).ShouldBe(["Which production C# services did you own, and for how long?"]);
        view.Blocks[2].Questions.Select(q => q.Question).ShouldBe(["Which clusters did you run in production?"]);
        view.Blocks[0].Findings.Select(f => (f.Interviewer, f.Finding, f.Note)).ShouldBe(
            [("Mert Deneme", InterviewFinding.StillUnclear, null), ("Ayşe Örnek", InterviewFinding.StillUnclear, "Could not name a service owned.")]);
        view.Interviews.Select(i => i.Interviewer).ShouldBe(["Mert Deneme", "Ayşe Örnek"]);
    }

    [Fact]
    public async Task AC1_the_replaced_scorecard_and_every_undecided_suggestion_are_absent_from_the_answer()
    {
        await SeedAc1Async();

        _bed.Kits.Calls.Clear();
        string body = JsonSerializer.Serialize(await ReadAsync(), Json);

        body.ShouldNotContain(ReplacedNote);
        body.ShouldNotContain("How did you profile a slow .NET service last time?");
        body.ShouldNotContain("How did you grow the engineers you led?");
        body.ShouldContain("Which production C# services did you own, and for how long?");
        _bed.Kits.Calls.ShouldBeEmpty("no suggestion text is held or read");
    }

    [Fact]
    public async Task AC1_AC5_HR_and_the_Hiring_Manager_receive_the_same_answer_even_when_the_Hiring_Manager_interviewed()
    {
        (_, FakeCurrentUser mert) = await SeedAc1Async();

        string hr = JsonSerializer.Serialize(await ReadAsync(), Json);
        _bed.Actor = mert;
        string hiringManager = JsonSerializer.Serialize(await ReadAsync(), Json);

        hiringManager.ShouldBe(hr);
    }

    [Fact]
    public async Task AC2_the_seeded_case_lists_still_open_and_findings_differ_in_the_blocks_order()
    {
        await SeedAc1Async();

        CandidateSummaryView view = await ReadAsync();

        // C#: Uncertain, only Still unclear → open. Team leadership: human Uncertain, Met and Not met findings → differ.
        // Kubernetes: Not met, one Not met → neither. English: human Met, one Met → neither.
        view.StillOpen.ShouldBe([_bed.Criteria[0].Id]);
        view.FindingsDiffer.ShouldBe([_bed.Criteria[1].Id]);
    }

    [Fact]
    public async Task AC3_without_an_assessment_the_blocks_are_not_assessed_and_the_interviews_are_shown()
    {
        await SubmitAsAsync(FakeCurrentUser.As(Role.HrSpecialist, Tenant), "Ayşe Örnek", _bed.AllNotCovered);

        CandidateSummaryView view = await ReadAsync();

        view.Glance!.Evidence.ShouldBe(SummaryEvidenceState.NotAssessed);
        view.Blocks.ShouldAllBe(b => b.Evidence == null);
        view.Interviews.ShouldHaveSingleItem();
        view.StillOpen.Count.ShouldBe(4);
    }

    [Fact]
    public async Task AC3_cv_replaced_or_removed_no_block_carries_a_verdict_passage_or_explanation_and_findings_stay()
    {
        await SeedAc1Async();
        _bed.Match.Store.DeleteEvidenceOf(_bed.Match.CvId);
        _bed.Match.Subject = _bed.Match.Subject with { Cv = new MatchSubjectCv(Guid.NewGuid(), CvFormat.Pdf, CvTextState.TextRead) };

        CandidateSummaryView replaced = await ReadAsync();
        _bed.Match.Subject = _bed.Match.Subject with { Cv = null };
        CandidateSummaryView removed = await ReadAsync();

        (replaced.Glance!.Evidence, removed.Glance!.Evidence).ShouldBe((SummaryEvidenceState.CvReplaced, SummaryEvidenceState.CvRemoved));
        foreach (CandidateSummaryView view in new[] { replaced, removed })
        {
            view.Glance!.Assessment.ShouldBeNull();
            view.Blocks.ShouldAllBe(b => b.Evidence == null);
            view.Blocks.SelectMany(b => b.Findings).Count().ShouldBe(8);
            string body = JsonSerializer.Serialize(view, Json);
            body.ShouldNotContain("Six years of C# and .NET in production.");
            body.ShouldNotContain("The CV does not say how long C# was used in production.");
        }
    }

    [Fact]
    public async Task AC3_the_newest_assessment_is_read_and_a_scorecard_submitted_before_it_is_marked()
    {
        await SeedAc1Async();
        _bed.Match.Engine.Time.Advance(TimeSpan.FromHours(1));
        await _bed.Match.AssessAsync(KitTestBed.AssessmentAnswer);

        CandidateSummaryView view = await ReadAsync();

        view.Blocks.Single(b => b.CriterionId == _bed.Criteria[1].Id).Evidence!.ShouldSatisfyAllConditions(
            e => e.Verdict.ShouldBe(MatchVerdict.Met, "the newest assessment carries no human verdict yet"),
            e => e.ByPerson.ShouldBeFalse());
        view.Interviews.ShouldAllBe(i => i.BeforeAssessment);
        view.Blocks.SelectMany(b => b.Findings).ShouldAllBe(f => f.BeforeAssessment);
    }

    [Fact]
    public async Task AC3_an_earlier_engine_version_is_marked_and_shown()
    {
        await _bed.AssessAsync();
        _bed.Match.ProductVersion.Version = "1.5.0+0456def";

        CandidateSummaryView view = await ReadAsync();

        (view.Glance!.Evidence, view.Glance.EarlierEngineVersion).ShouldBe((SummaryEvidenceState.Assessed, true));
        view.Blocks.ShouldAllBe(b => b.Evidence != null);
    }

    [Fact]
    public async Task AC3_a_removed_kit_question_is_absent()
    {
        await _bed.AssessAsync();
        await _bed.Editing.AddAsync(_bed.ApplicationId, _bed.Criteria[0].Id, "Which production services did you own?", null, KitTestBed.Ct);
        await _bed.Editing.AddAsync(_bed.ApplicationId, _bed.Criteria[0].Id, "Which services did you keep running at night?", null, KitTestBed.Ct);
        await _bed.Editing.RemoveAsync(_bed.Kits.Questions[0].Question.Id, KitTestBed.Ct);

        CandidateSummaryView view = await ReadAsync();

        view.Blocks.SelectMany(b => b.Questions).Select(q => q.Question).ShouldBe(["Which services did you keep running at night?"]);
    }

    [Fact]
    public async Task AC3_an_archived_application_of_a_closed_position_is_shown_with_its_state()
    {
        await SeedAc1Async();
        _bed.Match.Subject = _bed.Match.Subject with { Archived = true, PositionStatus = PositionStatus.Closed };

        CandidateSummaryView view = await ReadAsync();

        (view.State, view.Archived, view.PositionStatus).ShouldBe((CandidateSummaryState.Shown, true, PositionStatus.Closed));
        view.Blocks.Count.ShouldBe(4);
    }

    [Fact]
    public async Task AC3_from_the_day_after_the_retention_end_only_the_head_is_answered()
    {
        await SeedAc1Async();
        _bed.Match.Subject = _bed.Match.Subject with { RetentionEndsOn = _bed.Today.AddDays(-1) };

        CandidateSummaryView view = await ReadAsync();

        (view.State, view.CandidateBusinessId, view.Stage, view.PositionBusinessId).ShouldBe((CandidateSummaryState.RetentionEnded, "A-0042", ApplicationStage.Interview, "POZ-2026-001"));
        view.Glance.ShouldBeNull();
        (view.StillOpen.Count, view.FindingsDiffer.Count, view.Blocks.Count, view.Interviews.Count).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC3_on_the_retention_end_day_itself_the_summary_is_shown()
    {
        await SeedAc1Async();
        _bed.Match.Subject = _bed.Match.Subject with { RetentionEndsOn = _bed.Today };

        CandidateSummaryView view = await ReadAsync();

        view.State.ShouldBe(CandidateSummaryState.Shown);
        view.Blocks.Count.ShouldBe(4);
    }

    [Fact]
    public async Task AC3_when_the_day_turns_between_the_summarys_date_and_the_cards_the_answer_is_the_head_only()
    {
        // Review round 1, L-1: the summary reads its date on the retention end day; spec 0016's card reading reads its own a
        // moment later, after midnight, and answers RetentionEnded. That answer is the head only — not an exception.
        await SeedAc1Async();
        _bed.Match.Subject = _bed.Match.Subject with { RetentionEndsOn = _bed.Today };
        var summaryClock = new FakeTimeProvider(_bed.Match.Engine.Time.GetUtcNow());
        _bed.Match.Engine.Time.Advance(TimeSpan.FromDays(1));
        var reading = new CandidateSummaryReading(new PositionVisibility(_bed.Actor), _bed.Match.Store, _bed.Match.Reading, _bed.Kits, _bed.Match.Staff, summaryClock);

        CandidateSummaryView view = await new GetCandidateSummaryQueryHandler(reading).Handle(new GetCandidateSummaryQuery(_bed.ApplicationId), KitTestBed.Ct);

        (view.State, view.CandidateBusinessId, view.PreparedAt).ShouldBe((CandidateSummaryState.RetentionEnded, "A-0042", summaryClock.GetUtcNow()));
        view.Glance.ShouldBeNull();
        (view.StillOpen.Count, view.FindingsDiffer.Count, view.Blocks.Count, view.Interviews.Count).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC3_the_summary_reads_the_clock_once_so_its_date_and_prepared_at_agree()
    {
        // Review round 1, L-1: one read of the clock gives both the prepared-at time and the date the retention end is
        // compared with. A clock that moves a day on every read cannot split them: prepared on the end day, shown.
        await SeedAc1Async();
        DateTimeOffset endDay = _bed.Match.Engine.Time.GetUtcNow();
        _bed.Match.Subject = _bed.Match.Subject with { RetentionEndsOn = _bed.Today };
        var clock = new SteppingClock(endDay, TimeSpan.FromDays(1));
        var reading = new CandidateSummaryReading(new PositionVisibility(_bed.Actor), _bed.Match.Store, _bed.Match.Reading, _bed.Kits, _bed.Match.Staff, clock);

        CandidateSummaryView view = await new GetCandidateSummaryQueryHandler(reading).Handle(new GetCandidateSummaryQuery(_bed.ApplicationId), KitTestBed.Ct);

        (view.State, view.PreparedAt, view.Blocks.Count).ShouldBe((CandidateSummaryState.Shown, endDay, 4));
    }

    /// <summary>A clock that answers its start, then moves on by <c>step</c> after every read.</summary>
    private sealed class SteppingClock(DateTimeOffset start, TimeSpan step) : TimeProvider
    {
        private DateTimeOffset _next = start;

        public override DateTimeOffset GetUtcNow()
        {
            DateTimeOffset now = _next;
            _next += step;
            return now;
        }
    }

    [Fact]
    public async Task AC3_a_position_with_no_criteria_answers_no_blocks_and_its_interviews()
    {
        await SubmitAsAsync(FakeCurrentUser.As(Role.HrSpecialist, Tenant), "Ayşe Örnek", _bed.AllNotCovered);
        _bed.Match.Store.Position = _bed.Match.Store.Position! with { Criteria = [] };

        CandidateSummaryView view = await ReadAsync();

        view.Blocks.ShouldBeEmpty();
        view.Interviews.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AC4_reading_the_summary_writes_nothing_and_calls_no_engine()
    {
        await SeedAc1Async();
        int saves = _bed.Match.Store.Saves;
        int calls = _bed.Match.Engine.Provider.Requests.Count;
        int scorecards = _bed.Kits.Scorecards.Count;

        await ReadAsync();

        (_bed.Match.Store.Saves, _bed.Match.Engine.Provider.Requests.Count, _bed.Kits.Scorecards.Count, _bed.Kits.HasPending).ShouldBe((saves, calls, scorecards, false));
    }

    [Fact]
    public async Task AC5_a_position_not_naming_the_Hiring_Manager_is_not_found()
    {
        await SeedAc1Async();
        _bed.Actor = FakeCurrentUser.As(Role.HiringManager, Tenant);
        _bed.Match.Store.InScope = false;

        await Should.ThrowAsync<NotFoundException>(ReadAsync);
    }

    [Fact]
    public void AC5_the_query_admits_HR_and_the_Hiring_Manager_only_and_its_text_names_the_id_only()
    {
        var query = new GetCandidateSummaryQuery(Guid.NewGuid());

        query.Roles.ShouldBe(["HrSpecialist", "HrManager", "HiringManager"], ignoreOrder: true);
        query.ToString().ShouldBe($"GetCandidateSummaryQuery {{ ApplicationId = {query.ApplicationId} }}");
    }
}
