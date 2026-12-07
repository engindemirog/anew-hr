using System.Reflection;
using System.Text.RegularExpressions;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Applications;
using AnewHr.Application.Features.Applications.Queries.ListPositionApplications;
using AnewHr.Application.Features.Pipeline;
using AnewHr.ArchitectureTests.Planted.MaskedViews;
using Shouldly;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0010, AC-7 (S2, BR-04): the masked application view, and every type it holds, has no member named
/// like a name, e-mail, phone or other contact data, so no screening answer can carry one. A planted view
/// proves the check fails when one is added.
/// </summary>
public sealed partial class MaskedViewTests
{
    [GeneratedRegex("name|mail|phone|contact|address|birth|gender|photo|^age$", RegexOptions.IgnoreCase)]
    private static partial Regex PersonalDataMember();

    /// <summary>Every public member of the type and of the types it holds, by path, that is named like personal data.</summary>
    internal static IReadOnlyList<string> PersonalDataMembers(Type type) => Walk(type, type.Name, []).ToList();

    private static IEnumerable<string> Walk(Type type, string path, HashSet<Type> seen)
    {
        if (!seen.Add(type) || type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTimeOffset))
        {
            yield break;
        }

        IEnumerable<(string Name, Type? Type)> members = type.IsEnum
            ? Enum.GetNames(type).Select(n => (n, (Type?)null))
            : type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Select(p => (p.Name, (Type?)p.PropertyType));
        foreach ((string name, Type? memberType) in members)
        {
            if (PersonalDataMember().IsMatch(name))
            {
                yield return $"{path}.{name}";
            }

            if (memberType is not null)
            {
                foreach (string found in Walk(Nullable.GetUnderlyingType(memberType) ?? memberType, $"{path}.{name}", seen))
                {
                    yield return found;
                }
            }
        }
    }

    [Fact]
    public void The_masked_view_holds_exactly_the_id_the_business_id_the_stage_the_masked_flag_and_the_applied_time()
    {
        typeof(MaskedApplicationView).GetProperties().Select(p => p.Name)
            .ShouldBe(["Id", "CandidateBusinessId", "Stage", "Masked", "AppliedAt"], ignoreOrder: true);
    }

    [Fact]
    public void Neither_the_masked_view_nor_the_answer_holding_it_has_a_member_named_like_personal_data()
    {
        PersonalDataMembers(typeof(MaskedApplicationView)).ShouldBeEmpty();
        PersonalDataMembers(typeof(PositionApplicationsResponse)).ShouldBeEmpty();
        typeof(PositionApplicationsResponse).GetProperties().Select(p => p.PropertyType).ShouldBe([typeof(IReadOnlyList<MaskedApplicationView>)]);
        typeof(IApplicationRepository).GetMethod(nameof(IApplicationRepository.ListMaskedForPositionAsync))!.ReturnType
            .ShouldBe(typeof(Task<IReadOnlyList<MaskedApplicationView>>));
    }

    [Fact]
    public void Self_test_a_view_with_a_name_or_contact_member_is_found()
    {
        PersonalDataMembers(typeof(PlantedUnmaskedView)).ShouldBe(["PlantedUnmaskedView.FullName", "PlantedUnmaskedView.Contact", "PlantedUnmaskedView.Contact.Email"]);
    }

    // Spec 0011, AC-9: the pipeline's card, the pipeline answer, the application view with its history, and what
    // the write path loads are masked the same way.
    [Fact]
    public void The_pipeline_card_holds_exactly_the_masked_fields_the_stage_dates_and_the_archive_state()
    {
        typeof(PipelineCardView).GetProperties().Select(p => p.Name).ShouldBe(
            ["Id", "CandidateBusinessId", "Stage", "Masked", "AppliedAt", "InStageSince", "Archived", "ArchivedAt", "ArchiveReason", "Version", "RetentionEnded"],
            ignoreOrder: true);
        typeof(PipelineCardView).GetProperty(nameof(PipelineCardView.RetentionEnded))!.PropertyType.ShouldBe(typeof(bool), "a flag, never the date (spec 0020)");
        typeof(IPipelineRepository).GetMethod(nameof(IPipelineRepository.ListForPositionAsync))!.ReturnType
            .ShouldBe(typeof(Task<IReadOnlyList<PipelineCardView>>));
    }

    [Fact]
    public void No_pipeline_answer_has_a_member_named_like_personal_data_except_the_deciding_staff_members_name()
    {
        PersonalDataMembers(typeof(PipelineCardView)).ShouldBeEmpty();
        PersonalDataMembers(typeof(PositionPipelineView)).ShouldBeEmpty();
        PersonalDataMembers(typeof(PipelineApplication)).ShouldBeEmpty();

        // Spec 0020, AC-5 and AC-7 (S2): a bulk move answers a count and a stage; its refusal list ids, business ids and codes only.
        PersonalDataMembers(typeof(BulkMoveView)).ShouldBeEmpty();
        PersonalDataMembers(typeof(AnewHr.Application.Common.Errors.BulkMoveRefusal)).ShouldBeEmpty();
        typeof(BulkMoveView).GetProperties().Select(p => p.Name).ShouldBe(["Moved", "Stage"], ignoreOrder: true);
        typeof(AnewHr.Application.Common.Errors.BulkMoveRefusal).GetProperties().Select(p => p.Name).ShouldBe(["ApplicationId", "BusinessId", "Code"], ignoreOrder: true);

        // The history says who decided: a member of staff (spec 0011, Requirement 6), never the candidate.
        PersonalDataMembers(typeof(HistoryLineView)).ShouldBe(["HistoryLineView.ActorName"]);
        PersonalDataMembers(typeof(ApplicationView)).ShouldHaveSingleItem().ShouldEndWith(".ActorName");
        typeof(HistoryLineView).GetProperty(nameof(HistoryLineView.ActorName))!.PropertyType.ShouldBe(typeof(string));
    }

    // Spec 0016, AC-7 and AC-9 (S2): the match matrix names the candidate by business id only; the one name it shows is
    // the member of staff who recorded a human verdict. What the run reads of the application holds no name either.
    [Fact]
    public void The_match_matrix_has_no_member_named_like_personal_data_except_the_human_verdict_s_staff_name()
    {
        PersonalDataMembers(typeof(AnewHr.Application.Features.MatchAssessments.MatchAssessmentView))
            .ShouldBe(["MatchAssessmentView.Assessment.Rows.Item.HumanVerdict.ActorName"]);
        typeof(AnewHr.Application.Features.MatchAssessments.MatchAssessmentView).GetProperties().Select(p => p.Name)
            .ShouldBe(["ApplicationId", "CandidateBusinessId", "Unavailable", "Assessment"], ignoreOrder: true);
        PersonalDataMembers(typeof(MatchSubject)).ShouldBeEmpty();
    }

    // Spec 0018, AC-8 and AC-9 (S2): the interview kit and scorecards name the candidate by business id only; the names they
    // show are members of staff (who added a question, who asked for suggestions, who wrote a scorecard).
    [Fact]
    public void The_interview_kit_and_scorecards_have_no_member_named_like_personal_data_except_staff_names()
    {
        PersonalDataMembers(typeof(AnewHr.Application.Features.InterviewKits.InterviewKitView)).ShouldBeEmpty();
        PersonalDataMembers(typeof(AnewHr.Application.Features.InterviewKits.ScorecardView)).ShouldBeEmpty();
        typeof(AnewHr.Application.Features.InterviewKits.InterviewKitView).GetProperty("CandidateBusinessId")!.PropertyType.ShouldBe(typeof(string));
        typeof(AnewHr.Application.Features.InterviewKits.ScorecardView).GetProperties().Select(p => p.Name).ShouldNotContain("CandidateId");
    }

    // Spec 0017, AC-5 (S2): the comparison names candidates by business id only; the one name it holds is, as on the card,
    // the member of staff who recorded a human verdict. What it reads of the position and its applications holds none.
    [Fact]
    public void The_comparison_has_no_member_named_like_personal_data_except_the_human_verdict_s_staff_name()
    {
        PersonalDataMembers(typeof(AnewHr.Application.Features.MatchAssessments.ComparisonView))
            .ShouldBe(["ComparisonView.Columns.Item.Cells.Item.Evidence.HumanVerdict.ActorName"]);
        PersonalDataMembers(typeof(MatchColumnSubject)).ShouldBeEmpty();
        PersonalDataMembers(typeof(MatchPosition)).ShouldBeEmpty();
    }

    // Spec 0019, AC-5 (S2): the candidate summary names the candidate by business id only; the one member named like a name
    // is, as in the comparison cell it reuses, the staff member who recorded a human verdict (interviewers are staff too).
    [Fact]
    public void The_candidate_summary_has_no_member_named_like_personal_data_except_the_human_verdict_s_staff_name()
    {
        PersonalDataMembers(typeof(AnewHr.Application.Features.CandidateSummaries.CandidateSummaryView))
            .ShouldBe(["CandidateSummaryView.Blocks.Item.Evidence.Evidence.HumanVerdict.ActorName"]);
        typeof(AnewHr.Application.Features.CandidateSummaries.CandidateSummaryView).GetProperties().Select(p => p.Name).ShouldNotContain("CandidateId");
    }

    // Spec 0023, AC-4 (S2, S3): what another system reads holds ids, enums, dates and the position title only — no name, contact
    // data, free text or engine output; the read port projects straight into these views.
    [Fact]
    public void The_integration_views_hold_exactly_their_listed_fields_and_nothing_named_like_personal_data()
    {
        typeof(AnewHr.Application.Features.IntegrationApi.IntegrationPositionView).GetProperties().Select(p => p.Name)
            .ShouldBe(["BusinessId", "Title", "Status", "OpenedOn", "ClosedOn"], ignoreOrder: true);
        typeof(AnewHr.Application.Features.IntegrationApi.IntegrationApplicationView).GetProperties().Select(p => p.Name)
            .ShouldBe(["CandidateBusinessId", "Stage", "Status", "ArchiveReason", "AppliedOn", "InStageSince", "ArchivedOn"], ignoreOrder: true);
        typeof(AnewHr.Application.Features.IntegrationApi.IntegrationApplicationView).GetProperties()
            .Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBe(["CandidateBusinessId"], "no free text");
        typeof(AnewHr.Application.Features.IntegrationApi.IntegrationPositionView).GetProperties()
            .Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBe(["BusinessId", "Title"], ignoreOrder: true);
        PersonalDataMembers(typeof(AnewHr.Application.Features.IntegrationApi.IntegrationPage<AnewHr.Application.Features.IntegrationApi.IntegrationApplicationView>)).ShouldBeEmpty();
        PersonalDataMembers(typeof(AnewHr.Application.Features.IntegrationApi.IntegrationPage<AnewHr.Application.Features.IntegrationApi.IntegrationPositionView>)).ShouldBeEmpty();
        PersonalDataMembers(typeof(IntegrationApplicationRow)).ShouldBeEmpty();
        PersonalDataMembers(typeof(IntegrationPositionRef)).ShouldBeEmpty();
    }
}
