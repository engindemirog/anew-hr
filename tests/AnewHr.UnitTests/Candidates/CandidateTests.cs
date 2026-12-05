using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>Spec 0010, AC-1, AC-5, AC-6: a candidate, its business id, its consent changes and its retention end; an application.</summary>
public sealed class CandidateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 5);

    private static Candidate NewCandidate(ConsentStatus consent = ConsentStatus.Given, DateOnly? consentDate = null, DateOnly? retentionEndsOn = null) =>
        Candidate.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            "  Ayşe Yılmaz ",
            " ayse@example.test ",
            " +90 555 123 45 67 ",
            CandidateSource.Referral,
            consent,
            consent == ConsentStatus.Given ? consentDate ?? Today.AddDays(-10) : null,
            retentionEndsOn ?? Today.AddYears(1),
            Guid.NewGuid(),
            Now);

    [Theory]
    [InlineData(1, "A-0001")]
    [InlineData(42, "A-0042")]
    [InlineData(9999, "A-9999")]
    [InlineData(10000, "A-10000")]
    [InlineData(123456, "A-123456")]
    public void AC1_the_business_id_has_at_least_four_digits_and_grows_past_9999(int number, string expected) =>
        CandidateBusinessId.Format(number).ShouldBe(expected);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AC1_a_business_number_starts_at_one(int number) =>
        Should.Throw<ArgumentOutOfRangeException>(() => CandidateBusinessId.Format(number));

    [Fact]
    public void AC1_a_candidate_keeps_every_value_as_entered_names_e_mails_and_phones_trimmed()
    {
        Guid tenant = Guid.NewGuid();
        Guid actor = Guid.NewGuid();
        Candidate candidate = Candidate.Create(Guid.NewGuid(), tenant, 7, "  Ayşe Yılmaz ", " Ayse@Example.test ", "  ", CandidateSource.JobBoard, ConsentStatus.Given, Today, Today.AddYears(1), actor, Now);

        candidate.BusinessId.ShouldBe("A-0007");
        candidate.Number.ShouldBe(7);
        candidate.TenantId.ShouldBe(tenant);
        candidate.FullName.ShouldBe("Ayşe Yılmaz");
        candidate.Email.ShouldBe("Ayse@Example.test"); // stored as entered, not lower-cased (plan 0010, Risks)
        candidate.Phone.ShouldBeNull();
        candidate.Source.ShouldBe(CandidateSource.JobBoard);
        candidate.ConsentStatus.ShouldBe(ConsentStatus.Given);
        candidate.ConsentDate.ShouldBe(Today);
        candidate.RetentionEndsOn.ShouldBe(Today.AddYears(1));
        candidate.CreatedByUserId.ShouldBe(actor);
        candidate.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void AC3_intake_refuses_withdrawn_given_without_a_date_not_given_with_one_and_no_contact()
    {
        Should.Throw<ArgumentException>(() => Candidate.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "A", "a@b.c", null, CandidateSource.Email, ConsentStatus.Withdrawn, Today, Today.AddDays(1), Guid.NewGuid(), Now));
        Should.Throw<ArgumentException>(() => Candidate.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "A", "a@b.c", null, CandidateSource.Email, ConsentStatus.Given, null, Today.AddDays(1), Guid.NewGuid(), Now));
        Should.Throw<ArgumentException>(() => Candidate.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "A", "a@b.c", null, CandidateSource.Email, ConsentStatus.NotGiven, Today, Today.AddDays(1), Guid.NewGuid(), Now));
        Should.Throw<ArgumentException>(() => Candidate.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "A", " ", "", CandidateSource.Email, ConsentStatus.NotGiven, null, Today.AddDays(1), Guid.NewGuid(), Now));
    }

    [Theory]
    [InlineData(ConsentStatus.NotGiven, ConsentStatus.Given)]
    [InlineData(ConsentStatus.Given, ConsentStatus.Withdrawn)]
    [InlineData(ConsentStatus.Withdrawn, ConsentStatus.Given)]
    public void AC5_the_three_allowed_consent_changes_record_the_new_status_and_its_date(ConsentStatus from, ConsentStatus to)
    {
        Candidate candidate = InConsent(from);
        DateOnly date = Today.AddDays(-1);

        ConsentStatus before = candidate.RecordConsent(to, date);

        before.ShouldBe(from);
        candidate.ConsentStatus.ShouldBe(to);
        candidate.ConsentDate.ShouldBe(date);
    }

    [Theory]
    [InlineData(ConsentStatus.NotGiven, ConsentStatus.NotGiven)]
    [InlineData(ConsentStatus.Given, ConsentStatus.Given)]
    [InlineData(ConsentStatus.Withdrawn, ConsentStatus.Withdrawn)]
    [InlineData(ConsentStatus.NotGiven, ConsentStatus.Withdrawn)]
    [InlineData(ConsentStatus.Given, ConsentStatus.NotGiven)]
    [InlineData(ConsentStatus.Withdrawn, ConsentStatus.NotGiven)]
    public void AC5_any_other_consent_change_is_refused_and_nothing_changes(ConsentStatus from, ConsentStatus to)
    {
        Candidate candidate = InConsent(from);
        DateOnly? dateBefore = candidate.ConsentDate;

        Should.Throw<ConsentChangeRefusedException>(() => candidate.RecordConsent(to, Today)).Reason.ShouldBe(ConsentRefusal.Transition);

        candidate.ConsentStatus.ShouldBe(from);
        candidate.ConsentDate.ShouldBe(dateBefore);
    }

    [Fact]
    public void AC5_a_date_before_the_current_consent_date_is_refused_the_same_day_is_accepted()
    {
        Candidate candidate = NewCandidate(ConsentStatus.Given, consentDate: Today.AddDays(-5));

        Should.Throw<ConsentChangeRefusedException>(() => candidate.RecordConsent(ConsentStatus.Withdrawn, Today.AddDays(-6))).Reason.ShouldBe(ConsentRefusal.DateBeforeCurrent);
        candidate.ConsentStatus.ShouldBe(ConsentStatus.Given);

        candidate.RecordConsent(ConsentStatus.Withdrawn, Today.AddDays(-5));
        candidate.ConsentStatus.ShouldBe(ConsentStatus.Withdrawn);
    }

    [Fact]
    public void AC6_the_retention_end_runs_through_its_last_day_and_has_ended_the_day_after()
    {
        Candidate candidate = NewCandidate(retentionEndsOn: Today);

        candidate.RetentionEnded(Today.AddDays(-1)).ShouldBeFalse();
        candidate.RetentionEnded(Today).ShouldBeFalse("a candidate whose retention end is today can still be added");
        candidate.RetentionEnded(Today.AddDays(1)).ShouldBeTrue();
    }

    [Fact]
    public void AC6_an_application_starts_in_screening_masked_with_the_time_it_was_added()
    {
        Guid tenant = Guid.NewGuid(), candidate = Guid.NewGuid(), position = Guid.NewGuid(), actor = Guid.NewGuid();

        JobApplication application = JobApplication.Create(Guid.NewGuid(), tenant, candidate, position, actor, Now);

        application.Stage.ShouldBe(ApplicationStage.Screening);
        application.Masked.ShouldBeTrue();
        (application.TenantId, application.CandidateId, application.PositionId, application.CreatedByUserId).ShouldBe((tenant, candidate, position, actor));
        application.AppliedAt.ShouldBe(Now);
    }

    private static Candidate InConsent(ConsentStatus status)
    {
        if (status == ConsentStatus.Withdrawn)
        {
            Candidate given = NewCandidate(ConsentStatus.Given, consentDate: Today.AddDays(-20));
            given.RecordConsent(ConsentStatus.Withdrawn, Today.AddDays(-10));
            return given;
        }

        return NewCandidate(status, consentDate: Today.AddDays(-20));
    }
}
