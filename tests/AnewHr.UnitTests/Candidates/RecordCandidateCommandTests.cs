using AnewHr.Application.Features.Candidates.Commands.RecordCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>Spec 0010, AC-1, AC-2 (numbers in the handler), AC-9 (one record per recording, none when refused).</summary>
public sealed class RecordCandidateCommandTests
{
    [Theory]
    [InlineData(Role.HrSpecialist)]
    [InlineData(Role.HrManager)]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_record_a_candidate_numbered_from_A_0001(Role role)
    {
        var bed = new CandidateTestBed();
        bed.Actor = bed.As(role);

        RecordedCandidate first = await bed.RecordAsync(bed.Command(fullName: "  Ayşe Yılmaz ", email: " ayse@example.test ", phone: " +90 555 123 45 67 ", source: "Referral"));
        RecordedCandidate second = await bed.RecordAsync(bed.Command(consent: "NotGiven", consentDate: null));

        first.BusinessId.ShouldBe("A-0001");
        second.BusinessId.ShouldBe("A-0002");
        Candidate stored = bed.Store.Candidates.Single(c => c.Id == first.Id);
        (stored.FullName, stored.Email, stored.Phone).ShouldBe(("Ayşe Yılmaz", "ayse@example.test", "+90 555 123 45 67"));
        stored.Source.ShouldBe(CandidateSource.Referral);
        (stored.ConsentStatus, stored.ConsentDate).ShouldBe((ConsentStatus.Given, bed.Today));
        stored.RetentionEndsOn.ShouldBe(bed.Today.AddYears(1));
        stored.TenantId.ShouldBe(bed.TenantId);
        stored.CreatedByUserId.ShouldBe(bed.Actor.UserId!.Value);
        stored.CreatedAt.ShouldBe(CandidateTestBed.Start);
        Candidate notGiven = bed.Store.Candidates.Single(c => c.Id == second.Id);
        (notGiven.ConsentStatus, notGiven.ConsentDate).ShouldBe((ConsentStatus.NotGiven, (DateOnly?)null));
    }

    [Fact]
    public async Task AC1_the_10000th_candidate_gets_A_10000()
    {
        var bed = new CandidateTestBed();
        bed.Store.Counters[bed.TenantId] = 9999;

        (await bed.RecordAsync()).BusinessId.ShouldBe("A-10000");
    }

    [Fact]
    public async Task AC2_a_failed_recording_takes_no_number()
    {
        var bed = new CandidateTestBed();
        bed.Store.ChangedOnNextSave = true; // the save fails after the number was taken

        await Should.ThrowAsync<InvalidOperationException>(() => bed.RecordAsync());
        (await bed.RecordAsync()).BusinessId.ShouldBe("A-0001");
        bed.Store.Candidates.Count.ShouldBe(1);
        bed.Store.CandidateRecords.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC9_recording_writes_exactly_one_record_with_actor_time_candidate_kind_and_consent()
    {
        var bed = new CandidateTestBed();

        RecordedCandidate recorded = await bed.RecordAsync();

        CandidateChangeRecord record = bed.Store.CandidateRecords.ShouldHaveSingleItem();
        record.ActorUserId.ShouldBe(bed.Actor.UserId!.Value);
        record.TenantId.ShouldBe(bed.TenantId);
        record.CandidateId.ShouldBe(recorded.Id);
        record.Kind.ShouldBe(CandidateChangeKind.Created);
        record.At.ShouldBe(CandidateTestBed.Start);
        record.OldConsentStatus.ShouldBeNull();
        record.NewConsentStatus.ShouldBe(ConsentStatus.Given);
        bed.Store.Transactions.ShouldBe(1);
    }
}
