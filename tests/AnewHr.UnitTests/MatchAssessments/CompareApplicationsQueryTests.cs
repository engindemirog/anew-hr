using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.MatchAssessments.Queries.CompareApplications;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Recruiting;
using FluentValidation.Results;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>
/// Spec 0017, AC-1 to AC-4 and AC-6 on the reading side (<see cref="MatchComparison"/>), over spec 0016's test bed: every
/// column is read through 0016's own reading, so these tests also hold the comparison to the card. Synthetic people only.
/// </summary>
public sealed class CompareApplicationsQueryTests
{
    private const string OtherAnswer = """
        {"rows":[
          {"criterionNumber":1,"verdict":"notMet","explanation":"Yalnızca temel Docker bilgisi var.","passages":["Basic Docker knowledge."]},
          {"criterionNumber":2,"verdict":"met","explanation":"Altı yıl C# deneyimi belirtilmiş.","passages":["Six years of C# and .NET in production."]},
          {"criterionNumber":3,"verdict":"met","explanation":"İngilizce seviyesi belirtilmiş.","passages":["English: fluent (C1)."]}
        ]}
        """;

    private static readonly DateTimeOffset Day1 = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly MatchTestBed _bed = new();

    public CompareApplicationsQueryTests()
    {
        _bed.Store.Position = new MatchPosition(_bed.Subject.PositionId, "POZ-2026-001", "Backend Developer", _bed.Criteria);
    }

    private Guid PositionId => _bed.Subject.PositionId;

    /// <summary>Adds an application of the position (a column subject), added on the given day.</summary>
    private MatchSubject Add(string businessId, int day = 0, ApplicationStage stage = ApplicationStage.Screening)
    {
        MatchSubject subject = _bed.Subject with { ApplicationId = Guid.NewGuid(), CandidateId = Guid.NewGuid(), CandidateBusinessId = businessId };
        _bed.Store.Columns.Add(new MatchColumnSubject(subject, stage, Day1.AddDays(day)));
        return subject;
    }

    private void Change(MatchSubject subject, Func<MatchSubject, MatchSubject> change)
    {
        int at = _bed.Store.Columns.FindIndex(c => c.Subject.ApplicationId == subject.ApplicationId);
        _bed.Store.Columns[at] = _bed.Store.Columns[at] with { Subject = change(_bed.Store.Columns[at].Subject) };
    }

    /// <summary>Assesses one application through spec 0016's run, as HR would on its Application screen.</summary>
    private async Task<Guid> AssessAsync(MatchSubject subject, string answer = MatchTestBed.TypicalAnswer)
    {
        MatchSubject first = _bed.Subject;
        _bed.Subject = _bed.Store.Columns.Single(c => c.Subject.ApplicationId == subject.ApplicationId).Subject;
        try
        {
            return await _bed.AssessAsync(answer);
        }
        finally
        {
            _bed.Subject = first;
        }
    }

    private Task<ComparisonView> CompareAsync(params MatchSubject[] subjects) => _bed.Comparison.CompareAsync(PositionId, [.. subjects.Select(s => s.ApplicationId)], MatchTestBed.Ct);

    // ---- AC-1, AC-6: order ----

    [Fact]
    public async Task AC1_rows_are_every_must_have_then_every_nice_to_have_each_group_in_the_position_s_order()
    {
        MatchCriterion[] c = [.. _bed.Criteria];
        var extra = new MatchCriterion(Guid.NewGuid(), "Event sourcing", CriterionType.Preferred, "Ask for an example.");
        _bed.Store.Position = _bed.Store.Position! with { Criteria = [c[2], c[1], extra, c[0]] };

        ComparisonView view = await CompareAsync(Add("A-0001"), Add("A-0002", 1));

        view.Criteria.Select(r => (r.Id, r.Text, r.Type)).ShouldBe(
        [
            (c[1].Id, "Production Kubernetes", CriterionType.Required),
            (c[0].Id, "5+ years of C#", CriterionType.Required),
            (c[2].Id, "Fluent English", CriterionType.Preferred),
            (extra.Id, "Event sourcing", CriterionType.Preferred),
        ]);
        (view.PositionId, view.PositionBusinessId, view.PositionTitle).ShouldBe((PositionId, "POZ-2026-001", "Backend Developer"));
    }

    [Fact]
    public async Task AC1_columns_are_in_the_order_the_applications_were_added_ties_by_business_id_whatever_the_order_named()
    {
        MatchSubject third = Add("A-0003", day: 0);
        MatchSubject first = Add("A-0001", day: 2);
        MatchSubject tenth = Add("A-0010", day: 1);
        MatchSubject ninth = Add("A-0009", day: 1);

        ComparisonView view = await CompareAsync(first, tenth, third, ninth);

        view.Columns.Select(col => col.CandidateBusinessId).ShouldBe(["A-0003", "A-0009", "A-0010", "A-0001"]);
    }

    [Fact]
    public async Task AC6_swapping_two_applications_verdicts_leaves_the_column_order_unchanged()
    {
        MatchSubject a = Add("A-0001", day: 0);
        MatchSubject b = Add("A-0002", day: 1);
        await AssessAsync(a, MatchTestBed.TypicalAnswer);
        await AssessAsync(b, OtherAnswer);
        string[] before = [.. (await CompareAsync(b, a)).Columns.Select(col => col.CandidateBusinessId)];

        await AssessAsync(a, OtherAnswer);
        await AssessAsync(b, MatchTestBed.TypicalAnswer);
        ComparisonView after = await CompareAsync(b, a);

        after.Columns.Select(col => col.CandidateBusinessId).ShouldBe(before);
        after.Columns.Select(col => col.CandidateBusinessId).ShouldBe(["A-0001", "A-0002"]);
        after.Columns[0].Cells[0].Verdict.ShouldBe(MatchVerdict.NotMet, "the verdicts did swap");
    }

    // ---- AC-1, AC-2: heads and cells equal the card ----

    [Fact]
    public async Task AC1_a_column_head_holds_the_business_id_stage_archive_state_and_the_card_s_summary()
    {
        MatchSubject a = Add("A-0001", stage: ApplicationStage.Interview);
        MatchSubject b = Add("A-0002", day: 1);
        await AssessAsync(a);
        Change(b, s => s with { Archived = true });

        ComparisonView view = await CompareAsync(a, b);

        view.Columns.Select(col => (col.ApplicationId, col.CandidateBusinessId, col.Stage, col.Archived, col.State)).ShouldBe(
        [
            (a.ApplicationId, "A-0001", ApplicationStage.Interview, false, ComparisonColumnState.Assessed),
            (b.ApplicationId, "A-0002", ApplicationStage.Screening, true, ComparisonColumnState.NotAssessed),
        ]);
        view.Columns[0].Summary.ShouldBe((await _bed.Reading.ViewAsync(a.ApplicationId, MatchTestBed.Ct)).Assessment!.Summary);
        view.Columns[0].Summary.ShouldBe(new MatchSummaryView(1, 3, 1, 0));
    }

    [Fact]
    public async Task AC2_every_cell_equals_its_row_on_the_application_s_card_a_human_verdict_over_the_engine_s()
    {
        _bed.Staff.Names[_bed.Hr.UserId!.Value] = "Deniz Aksoy";
        MatchSubject a = Add("A-0001");
        MatchSubject b = Add("A-0002", day: 1);
        Guid assessed = await AssessAsync(a);
        await AssessAsync(b, OtherAnswer);
        await _bed.Verdicts.RecordAsync(assessed, _bed.Criteria[1].Id, MatchVerdict.Met, "Ran clusters at the previous job.", MatchTestBed.Ct);

        ComparisonView view = await CompareAsync(a, b);

        foreach (ComparisonColumnView column in view.Columns)
        {
            MatchAssessmentDetails card = (await _bed.Reading.ViewAsync(column.ApplicationId, MatchTestBed.Ct)).Assessment!;
            column.Cells.Count.ShouldBe(card.Rows.Count);
            foreach (ComparisonCellView cell in column.Cells)
            {
                MatchRowView row = card.Rows.Single(r => r.CriterionId == cell.CriterionId);
                cell.Evidence.ShouldBeEquivalentTo(row);
                (cell.Verdict, cell.ByPerson).ShouldBe((row.HumanVerdict?.Verdict ?? row.Verdict, row.HumanVerdict is not null));
            }
        }

        ComparisonCellView human = view.Columns[0].Cells.Single(c => c.CriterionId == _bed.Criteria[1].Id);
        (human.Verdict, human.ByPerson, human.Evidence.Verdict).ShouldBe((MatchVerdict.Met, true, MatchVerdict.NotMet));
        human.Evidence.HumanVerdict.ShouldBe(new HumanVerdictView(MatchVerdict.Met, "Ran clusters at the previous job.", "Deniz Aksoy", _bed.Engine.Time.GetUtcNow()));
        view.Columns[0].Summary.ShouldBe(new MatchSummaryView(2, 3, 1, 1));
    }

    [Fact]
    public async Task AC2_of_two_human_verdicts_on_a_row_the_newer_is_shown()
    {
        MatchSubject a = Add("A-0001");
        Guid assessed = await AssessAsync(a);
        await _bed.Verdicts.RecordAsync(assessed, _bed.Criteria[2].Id, MatchVerdict.NotMet, "No certificate was shown.", MatchTestBed.Ct);
        _bed.Engine.Time.Advance(TimeSpan.FromMinutes(5));
        await _bed.Verdicts.RecordAsync(assessed, _bed.Criteria[2].Id, MatchVerdict.Met, "Certificate shown in the interview.", MatchTestBed.Ct);

        ComparisonCellView cell = (await CompareAsync(a, Add("A-0002", 1))).Columns[0].Cells.Single(c => c.CriterionId == _bed.Criteria[2].Id);

        (cell.Verdict, cell.ByPerson, cell.Evidence.HumanVerdict!.Note).ShouldBe((MatchVerdict.Met, true, "Certificate shown in the interview."));
    }

    [Fact]
    public async Task AC2_an_engine_met_without_an_accepted_passage_is_uncertain_with_the_passage_not_found_flag()
    {
        MatchSubject a = Add("A-0001");
        await AssessAsync(a, """
            {"rows":[
              {"criterionNumber":1,"verdict":"met","explanation":"Uzun süreli C# deneyimi.","passages":["Twelve years of Rust at a famous company."]},
              {"criterionNumber":2,"verdict":"notMet","explanation":"Yalnızca temel Docker bilgisi var.","passages":["Basic Docker knowledge."]},
              {"criterionNumber":3,"verdict":"uncertain","explanation":"Sertifika beyanı yok.","passages":[]}
            ]}
            """);

        ComparisonCellView cell = (await CompareAsync(a, Add("A-0002", 1))).Columns[0].Cells[0];

        (cell.Verdict, cell.ByPerson, cell.Evidence.PassageNotFound, cell.Evidence.Passages.Count).ShouldBe((MatchVerdict.Uncertain, false, true, 0));
    }

    [Fact]
    public async Task AC2_only_the_newest_assessment_is_read_an_older_one_s_verdicts_and_human_verdicts_never_appear()
    {
        MatchSubject a = Add("A-0001");
        Guid older = await AssessAsync(a);
        await _bed.Verdicts.RecordAsync(older, _bed.Criteria[0].Id, MatchVerdict.NotMet, "Reference check disagreed.", MatchTestBed.Ct);
        await AssessAsync(a, OtherAnswer);

        ComparisonColumnView column = (await CompareAsync(a, Add("A-0002", 1))).Columns[0];

        column.Cells.Select(c => (c.Verdict, c.ByPerson)).ShouldBe([(MatchVerdict.NotMet, false), (MatchVerdict.Met, false), (MatchVerdict.Met, false)]);
        column.Cells.ShouldAllBe(c => c.Evidence.HumanVerdict == null);
    }

    // ---- AC-3: column states ----

    [Fact]
    public async Task AC3_one_comparison_mixes_not_assessed_cv_replaced_cv_removed_and_retention_ended_columns_with_no_verdicts()
    {
        MatchSubject none = Add("A-0001", day: 0);
        MatchSubject replaced = Add("A-0002", day: 1);
        MatchSubject removed = Add("A-0003", day: 2);
        MatchSubject ended = Add("A-0004", day: 3);
        Guid replacedId = await AssessAsync(replaced);
        Guid removedId = await AssessAsync(removed);
        await AssessAsync(ended);
        _bed.Store.Evidence.RemoveAll(e => e.AssessmentId == replacedId || e.AssessmentId == removedId);
        Change(replaced, s => s with { Cv = new MatchSubjectCv(Guid.NewGuid(), CvFormat.Docx, CvTextState.TextRead) });
        Change(removed, s => s with { Cv = null });
        Change(ended, s => s with { RetentionEndsOn = _bed.Today.AddDays(-1) });

        ComparisonView view = await CompareAsync(ended, removed, replaced, none);

        view.Columns.Select(col => (col.CandidateBusinessId, col.State, col.EarlierEngineVersion, col.Summary, col.Cells.Count)).ShouldBe(
        [
            ("A-0001", ComparisonColumnState.NotAssessed, false, (MatchSummaryView?)null, 0),
            ("A-0002", ComparisonColumnState.CvReplaced, false, null, 0),
            ("A-0003", ComparisonColumnState.CvRemoved, false, null, 0),
            ("A-0004", ComparisonColumnState.RetentionEnded, false, null, 0),
        ]);
    }

    [Fact]
    public async Task AC3_a_retention_end_of_today_still_shows_the_assessment_and_yesterday_reads_nothing_of_it()
    {
        MatchSubject a = Add("A-0001");
        MatchSubject b = Add("A-0002", day: 1);
        await AssessAsync(a);
        await AssessAsync(b);
        Change(a, s => s with { RetentionEndsOn = _bed.Today });
        Change(b, s => s with { RetentionEndsOn = _bed.Today.AddDays(-1) });
        _bed.Store.Reads.Clear();

        ComparisonView view = await CompareAsync(a, b);

        view.Columns.Select(col => (col.State, col.Cells.Count)).ShouldBe([(ComparisonColumnState.Assessed, 3), (ComparisonColumnState.RetentionEnded, 0)]);
        _bed.Store.Reads.ShouldBe(["position", "columns", "newest"], "the ended column's assessment is never read");
    }

    [Fact]
    public async Task AC3_an_assessment_made_with_an_earlier_engine_version_is_marked_and_shown_as_usual()
    {
        MatchSubject a = Add("A-0001");
        await AssessAsync(a);
        _bed.ProductVersion.Version = "1.5.0+4567def";

        ComparisonColumnView column = (await CompareAsync(a, Add("A-0002", 1))).Columns[0];

        (column.State, column.EarlierEngineVersion, column.Cells.Count).ShouldBe((ComparisonColumnState.Assessed, true, 3));
    }

    [Fact]
    public async Task AC3_a_criterion_the_assessment_has_no_row_for_has_no_cell()
    {
        MatchSubject a = Add("A-0001");
        await AssessAsync(a);
        var added = new MatchCriterion(Guid.NewGuid(), "Event sourcing", CriterionType.Required, "Ask for an example.");
        _bed.Store.Position = _bed.Store.Position! with { Criteria = [.. _bed.Criteria, added] };

        ComparisonView view = await CompareAsync(a, Add("A-0002", 1));

        view.Criteria.Count.ShouldBe(4);
        view.Columns[0].Cells.Select(c => c.CriterionId).ShouldBe([_bed.Criteria[0].Id, _bed.Criteria[1].Id, _bed.Criteria[2].Id]);
    }

    [Fact]
    public async Task AC3_a_position_with_no_criteria_has_no_rows_and_no_cells()
    {
        MatchSubject a = Add("A-0001");
        await AssessAsync(a);
        _bed.Store.Position = _bed.Store.Position! with { Criteria = [] };

        ComparisonView view = await CompareAsync(a, Add("A-0002", 1));

        view.Criteria.ShouldBeEmpty();
        view.Columns.ShouldAllBe(c => c.Cells.Count == 0);
    }

    // ---- AC-4, AC-5: refused and not found ----

    [Theory]
    [InlineData(1, Comparison.Count)]
    [InlineData(5, Comparison.Count)]
    [InlineData(0, Comparison.Count)]
    [InlineData(2, null)]
    [InlineData(3, null)]
    [InlineData(4, null)]
    public void AC4_two_to_four_applications_are_accepted_and_any_other_count_is_refused(int count, string? error)
    {
        ValidationResult result = new CompareApplicationsQueryValidator().Validate(new CompareApplicationsQuery(Guid.NewGuid(), [.. Enumerable.Range(0, count).Select(_ => Guid.NewGuid())]));

        result.Errors.Select(e => e.ErrorMessage).ShouldBe(error is null ? [] : [error]);
    }

    [Fact]
    public void AC4_an_application_named_twice_is_refused()
    {
        Guid twice = Guid.NewGuid();

        new CompareApplicationsQueryValidator().Validate(new CompareApplicationsQuery(Guid.NewGuid(), [twice, Guid.NewGuid(), twice]))
            .Errors.Select(e => e.ErrorMessage).ShouldBe([CompareApplicationsQueryValidator.Duplicate]);
    }

    [Fact]
    public async Task AC4_an_unknown_application_or_one_of_another_position_is_not_found_before_any_assessment_is_read()
    {
        MatchSubject a = Add("A-0001");
        await AssessAsync(a);
        MatchSubject elsewhere = _bed.Subject with { ApplicationId = Guid.NewGuid(), PositionId = Guid.NewGuid(), CandidateBusinessId = "A-0099" };
        _bed.Store.Columns.Add(new MatchColumnSubject(elsewhere, ApplicationStage.Screening, Day1));
        _bed.Store.Reads.Clear();

        await Should.ThrowAsync<NotFoundException>(() => _bed.Comparison.CompareAsync(PositionId, [a.ApplicationId, Guid.NewGuid()], MatchTestBed.Ct));
        await Should.ThrowAsync<NotFoundException>(() => _bed.Comparison.CompareAsync(PositionId, [a.ApplicationId, elsewhere.ApplicationId], MatchTestBed.Ct));

        _bed.Store.Reads.ShouldBe(["position", "columns", "position", "columns"]);
    }

    [Fact]
    public async Task AC5_a_position_outside_the_row_rule_or_unknown_is_not_found_before_any_application_is_read()
    {
        MatchSubject a = Add("A-0001");
        MatchSubject b = Add("A-0002", 1);

        await Should.ThrowAsync<NotFoundException>(() => _bed.Comparison.CompareAsync(Guid.NewGuid(), [a.ApplicationId, b.ApplicationId], MatchTestBed.Ct));
        _bed.Store.InScope = false;
        await Should.ThrowAsync<NotFoundException>(() => CompareAsync(a, b));

        _bed.Store.Reads.ShouldBe(["position", "position"]);
    }

    [Fact]
    public async Task AC1_a_comparison_calls_no_engine_and_writes_nothing()
    {
        MatchSubject a = Add("A-0001");
        Guid assessed = await AssessAsync(a);
        await _bed.Verdicts.RecordAsync(assessed, _bed.Criteria[0].Id, MatchVerdict.NotMet, "Reference check disagreed.", MatchTestBed.Ct);
        (int calls, int saves, int assessments, int verdicts) = (_bed.Engine.Provider.ModelsSeen.Count, _bed.Store.Saves, _bed.Store.Assessments.Count, _bed.Store.HumanVerdicts.Count);

        await CompareAsync(a, Add("A-0002", 1));

        (_bed.Engine.Provider.ModelsSeen.Count, _bed.Store.Saves, _bed.Store.Assessments.Count, _bed.Store.HumanVerdicts.Count).ShouldBe((calls, saves, assessments, verdicts));
        _bed.Store.HasOpenTransaction.ShouldBeFalse();
    }

    private static class Comparison
    {
        public const string Count = CompareApplicationsQueryValidator.Count;
    }
}
