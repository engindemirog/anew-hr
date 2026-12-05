using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>Spec 0011, AC-8 at the domain: an entry copies the decision and names the candidate by business id only; a rationale keeps its bounds.</summary>
public sealed class AuditLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AC8_an_entry_holds_the_actor_time_action_application_candidate_position_stages_and_reason()
    {
        JobApplication application = JobApplicationStageTests.InStage(ApplicationStage.Offer);
        ApplicationDecision decision = application.Archive(ArchiveReason.OfferDeclined, Now);
        Guid actor = Guid.NewGuid();

        AuditLogEntry entry = AuditLogEntry.ForApplication(Guid.NewGuid(), actor, application, "A-0042", decision);

        (entry.TenantId, entry.ActorUserId, entry.At, entry.Action).ShouldBe((application.TenantId, actor, Now, AuditAction.ApplicationArchived));
        (entry.ApplicationId, entry.CandidateId, entry.CandidateBusinessId, entry.PositionId).ShouldBe((application.Id, application.CandidateId, "A-0042", application.PositionId));
        (entry.FromStage, entry.ToStage, entry.ArchiveReason).ShouldBe((ApplicationStage.Offer, ApplicationStage.Offer, (ArchiveReason?)ArchiveReason.OfferDeclined));
    }

    [Theory]
    [InlineData("Ayşe Yılmaz")]
    [InlineData("ayse@example.test")]
    [InlineData("A-12")]
    [InlineData("A-0001 Ayşe")]
    [InlineData("")]
    public void AC8_an_entry_refuses_anything_but_a_business_id_for_the_candidate(string candidate)
    {
        JobApplication application = JobApplicationStageTests.InStage(ApplicationStage.Screening);
        ApplicationDecision decision = application.Move(ApplicationStage.Interview, Now);

        Should.Throw<ArgumentException>(() => AuditLogEntry.ForApplication(Guid.NewGuid(), Guid.NewGuid(), application, candidate, decision));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void AC2_a_rationale_of_10_to_1000_characters_after_trimming_is_kept_with_its_line_breaks(int length)
    {
        var rationale = new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), "\n  " + new string('x', length) + " \r\n");

        rationale.Text.ShouldBe(new string('x', length));
        new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), "line one\nline <b>two</b>").Text.ShouldBe("line one\nline <b>two</b>");
    }

    [Theory]
    [InlineData(9)]
    [InlineData(1001)]
    public void AC2_a_rationale_out_of_bounds_after_trimming_is_refused(int length) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), " " + new string('x', length) + " "));

    [Fact]
    public void AC2_a_rationale_counts_code_points_as_the_database_does()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), "Uygun 👍👍👍"));
        new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), "Uygun! 👍👍👍").Text.ShouldBe("Uygun! 👍👍👍");
        new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), string.Concat(Enumerable.Repeat("👍", 1000))).Text.Length.ShouldBe(2000);
    }

    [Fact]
    public void AC8_a_rationale_never_shows_its_text_in_its_text_form()
    {
        new AuditRationale(Guid.NewGuid(), Guid.NewGuid(), "A secret rationale text").ToString().ShouldNotContain("secret");
    }
}
