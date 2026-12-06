using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>
/// Spec 0011, AC-1 to AC-4 at the domain: one step at a time forward or back, archive in any stage with a reason,
/// restore to the archived stage; every refusal changes nothing, and every change returns its decision.
/// </summary>
public sealed class JobApplicationStageTests
{
    private static readonly DateTimeOffset Applied = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    private static JobApplication NewApplication() =>
        JobApplication.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Applied);

    /// <summary>An active application in <paramref name="stage"/>, reached by moves.</summary>
    internal static JobApplication InStage(ApplicationStage stage, DateTimeOffset? at = null)
    {
        JobApplication application = NewApplication();
        for (int next = 1; next <= (int)stage; next++)
        {
            application.Move((ApplicationStage)next, MoveReasons.For((ApplicationStage)next)[0], at ?? Applied.AddDays(next));
        }

        return application;
    }

    public static TheoryData<ApplicationStage, ApplicationStage> EveryPair()
    {
        var pairs = new TheoryData<ApplicationStage, ApplicationStage>();
        foreach (ApplicationStage from in Enum.GetValues<ApplicationStage>())
        {
            foreach (ApplicationStage to in Enum.GetValues<ApplicationStage>())
            {
                pairs.Add(from, to);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(EveryPair))]
    public void AC2_of_the_16_stage_pairs_only_one_step_forward_or_back_is_allowed(ApplicationStage from, ApplicationStage to)
    {
        JobApplication application = InStage(from);
        bool allowed = Math.Abs((int)to - (int)from) == 1;

        if (allowed)
        {
            MoveReason? reason = to > from ? MoveReason.Other : null;
            ApplicationDecision decision = application.Move(to, reason, Now);

            decision.ShouldBe(new ApplicationDecision(AuditAction.ApplicationMoved, from, to, null, Now, reason));
            application.Stage.ShouldBe(to);
            application.StageChangedAt.ShouldBe(Now);
            application.InStageSince.ShouldBe(Now);
        }
        else
        {
            DateTimeOffset? before = application.StageChangedAt;
            Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(to, MoveReason.Other, Now)).Reason.ShouldBe(ApplicationRefusal.Transition);
            application.Stage.ShouldBe(from);
            application.StageChangedAt.ShouldBe(before);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void AC2_a_stage_outside_the_four_is_refused(int to)
    {
        JobApplication application = InStage(ApplicationStage.Outcome);

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Move((ApplicationStage)to, MoveReason.Other, Now)).Reason.ShouldBe(ApplicationRefusal.Transition);
        application.Stage.ShouldBe(ApplicationStage.Outcome);
    }

    [Fact]
    public void AC1_a_new_application_is_in_Screening_since_it_was_applied_and_masked()
    {
        JobApplication application = NewApplication();

        application.InStageSince.ShouldBe(Applied);
        application.StageChangedAt.ShouldBeNull();
        application.IsArchived.ShouldBeFalse();
        application.Masked.ShouldBeTrue();
    }

    [Fact]
    public void AC9_moving_to_Interview_unmasks_nothing()
    {
        JobApplication application = NewApplication();

        application.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, Now);

        application.Masked.ShouldBeTrue();
    }

    [Theory]
    [InlineData(ApplicationStage.Screening, ArchiveReason.DoesNotMeetCriteria)]
    [InlineData(ApplicationStage.Interview, ArchiveReason.CandidateWithdrew)]
    [InlineData(ApplicationStage.Offer, ArchiveReason.OfferDeclined)]
    [InlineData(ApplicationStage.Outcome, ArchiveReason.PositionClosedOrFilled)]
    [InlineData(ApplicationStage.Screening, ArchiveReason.NoResponse)]
    [InlineData(ApplicationStage.Offer, ArchiveReason.Other)]
    public void AC3_an_application_is_archived_in_its_stage_with_a_reason_and_keeps_the_stage(ApplicationStage stage, ArchiveReason reason)
    {
        JobApplication application = InStage(stage);

        ApplicationDecision decision = application.Archive(reason, Now);

        decision.ShouldBe(new ApplicationDecision(AuditAction.ApplicationArchived, stage, stage, reason, Now));
        (application.Stage, application.IsArchived, application.ArchivedAt, application.ArchiveReason).ShouldBe((stage, true, (DateTimeOffset?)Now, (ArchiveReason?)reason));
    }

    [Fact]
    public void AC3_an_archived_application_is_not_archived_again_and_keeps_its_first_reason()
    {
        JobApplication application = InStage(ApplicationStage.Interview);
        application.Archive(ArchiveReason.NoResponse, Applied.AddDays(3));

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Archive(ArchiveReason.Other, Now)).Reason.ShouldBe(ApplicationRefusal.Archived);
        (application.ArchiveReason, application.ArchivedAt).ShouldBe(((ArchiveReason?)ArchiveReason.NoResponse, (DateTimeOffset?)Applied.AddDays(3)));
    }

    [Fact]
    public void AC3_a_reason_outside_the_list_is_refused_and_nothing_changes()
    {
        JobApplication application = InStage(ApplicationStage.Offer);

        Should.Throw<ArgumentOutOfRangeException>(() => application.Archive((ArchiveReason)99, Now));
        application.IsArchived.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ApplicationStage.Screening)]
    [InlineData(ApplicationStage.Interview)]
    [InlineData(ApplicationStage.Outcome)]
    public void AC2_an_archived_application_is_not_moved(ApplicationStage stage)
    {
        JobApplication application = InStage(stage);
        application.Archive(ArchiveReason.Other, Applied.AddDays(9));
        ApplicationStage target = stage == ApplicationStage.Outcome ? ApplicationStage.Offer : stage + 1;

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(target, stage == ApplicationStage.Outcome ? null : MoveReason.Other, Now)).Reason.ShouldBe(ApplicationRefusal.Archived);
        application.Stage.ShouldBe(stage);
    }

    [Theory]
    [InlineData(ApplicationStage.Screening)]
    [InlineData(ApplicationStage.Interview)]
    [InlineData(ApplicationStage.Offer)]
    [InlineData(ApplicationStage.Outcome)]
    public void AC4_a_restore_returns_the_application_to_the_stage_it_was_archived_from(ApplicationStage stage)
    {
        JobApplication application = InStage(stage);
        application.Archive(ArchiveReason.CandidateWithdrew, Applied.AddDays(9));

        ApplicationDecision decision = application.Restore(Now);

        decision.ShouldBe(new ApplicationDecision(AuditAction.ApplicationRestored, stage, stage, null, Now));
        (application.Stage, application.IsArchived, application.ArchivedAt, application.ArchiveReason).ShouldBe((stage, false, (DateTimeOffset?)null, (ArchiveReason?)null));
        application.InStageSince.ShouldBe(Now);
    }

    [Fact]
    public void AC4_an_application_that_is_not_archived_is_not_restored()
    {
        JobApplication application = InStage(ApplicationStage.Offer);
        DateTimeOffset? before = application.StageChangedAt;

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Restore(Now)).Reason.ShouldBe(ApplicationRefusal.NotArchived);
        (application.Stage, application.StageChangedAt).ShouldBe((ApplicationStage.Offer, before));
    }

    [Fact]
    public void AC4_after_a_restore_the_application_moves_again()
    {
        JobApplication application = InStage(ApplicationStage.Interview);
        application.Archive(ArchiveReason.Other, Applied.AddDays(9));
        application.Restore(Applied.AddDays(10));

        application.Move(ApplicationStage.Offer, MoveReason.InterviewPositive, Now).To.ShouldBe(ApplicationStage.Offer);
    }

    [Fact]
    public void S0020_AC1_each_target_stage_has_exactly_its_fixed_reason_list_and_Screening_none()
    {
        MoveReasons.For(ApplicationStage.Screening).ShouldBeEmpty();
        MoveReasons.For(ApplicationStage.Interview).ShouldBe([MoveReason.MeetsMustHaves, MoveReason.PointsToClarify, MoveReason.Other]);
        MoveReasons.For(ApplicationStage.Offer).ShouldBe([MoveReason.InterviewPositive, MoveReason.ReferencesChecked, MoveReason.Other]);
        MoveReasons.For(ApplicationStage.Outcome).ShouldBe([MoveReason.OfferAccepted, MoveReason.ProcessCompleted, MoveReason.Other]);
        Enum.GetValues<MoveReason>().ShouldBe(Enum.GetValues<ApplicationStage>().SelectMany(MoveReasons.For).Distinct(), ignoreOrder: true);
    }

    public static TheoryData<ApplicationStage, MoveReason> EveryForwardTargetAndReason()
    {
        var pairs = new TheoryData<ApplicationStage, MoveReason>();
        foreach (ApplicationStage to in new[] { ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome })
        {
            foreach (MoveReason reason in Enum.GetValues<MoveReason>())
            {
                pairs.Add(to, reason);
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(EveryForwardTargetAndReason))]
    public void S0020_AC1_AC2_a_forward_move_takes_only_a_reason_of_its_target_stage_s_list(ApplicationStage to, MoveReason reason)
    {
        JobApplication application = InStage(to - 1);
        DateTimeOffset? before = application.StageChangedAt;

        if (MoveReasons.For(to).Contains(reason))
        {
            application.Move(to, reason, Now).ShouldBe(new ApplicationDecision(AuditAction.ApplicationMoved, to - 1, to, null, Now, reason));
            application.Stage.ShouldBe(to);
        }
        else
        {
            Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(to, reason, Now)).Reason.ShouldBe(ApplicationRefusal.ReasonNotAllowed);
            (application.Stage, application.StageChangedAt).ShouldBe((to - 1, before));
        }
    }

    [Theory]
    [InlineData(ApplicationStage.Interview)]
    [InlineData(ApplicationStage.Offer)]
    [InlineData(ApplicationStage.Outcome)]
    public void S0020_AC2_a_forward_move_without_a_reason_or_with_an_unknown_one_is_refused_and_changes_nothing(ApplicationStage to)
    {
        JobApplication application = InStage(to - 1);
        DateTimeOffset? before = application.StageChangedAt;

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(to, null, Now)).Reason.ShouldBe(ApplicationRefusal.ReasonRequired);
        Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(to, (MoveReason)99, Now)).Reason.ShouldBe(ApplicationRefusal.ReasonNotAllowed);
        (application.Stage, application.StageChangedAt).ShouldBe((to - 1, before));
    }

    [Theory]
    [InlineData(ApplicationStage.Interview, MoveReason.MeetsMustHaves)]
    [InlineData(ApplicationStage.Offer, MoveReason.InterviewPositive)]
    [InlineData(ApplicationStage.Outcome, MoveReason.Other)]
    public void S0020_AC3_a_step_back_refuses_any_reason_even_one_of_its_target_s_list_and_takes_none(ApplicationStage from, MoveReason reason)
    {
        JobApplication application = InStage(from);
        DateTimeOffset? before = application.StageChangedAt;

        Should.Throw<ApplicationDecisionRefusedException>(() => application.Move(from - 1, reason, Now)).Reason.ShouldBe(ApplicationRefusal.ReasonNotAllowed);
        (application.Stage, application.StageChangedAt).ShouldBe((from, before));

        application.Move(from - 1, null, Now).ShouldBe(new ApplicationDecision(AuditAction.ApplicationMoved, from, from - 1, null, Now));
    }
}
