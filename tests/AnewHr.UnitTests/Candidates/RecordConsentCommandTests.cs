using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>Spec 0010, AC-5 (consent changes in the handler), AC-8 (not found), AC-9 (one record, none when refused).</summary>
public sealed class RecordConsentCommandTests
{
    [Theory]
    [InlineData(ConsentStatus.NotGiven, "Given")]
    [InlineData(ConsentStatus.Given, "Withdrawn")]
    [InlineData(ConsentStatus.Withdrawn, "Given")]
    public async Task AC5_each_allowed_change_shows_the_new_status_and_writes_one_record(ConsentStatus from, string to)
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(from);
        uint before = bed.Store.VersionOf(candidate);

        CandidateDetails details = await bed.ConsentAsync(candidate.Id, to, bed.Today);

        details.ConsentStatus.ToString().ShouldBe(to);
        details.ConsentDate.ShouldBe(bed.Today);
        details.Version.ShouldNotBe(before);
        CandidateChangeRecord record = bed.Store.CandidateRecords.ShouldHaveSingleItem();
        (record.Kind, record.OldConsentStatus, record.NewConsentStatus.ToString()).ShouldBe((CandidateChangeKind.ConsentRecorded, (ConsentStatus?)from, to));
        (record.CandidateId, record.ActorUserId, record.At).ShouldBe((candidate.Id, bed.Actor.UserId!.Value, CandidateTestBed.Start));
    }

    [Theory]
    [InlineData(ConsentStatus.Given, "Given")]
    [InlineData(ConsentStatus.NotGiven, "NotGiven")]
    [InlineData(ConsentStatus.NotGiven, "Withdrawn")]
    [InlineData(ConsentStatus.Withdrawn, "Withdrawn")]
    public async Task AC5_any_other_change_is_refused_and_writes_no_record(ConsentStatus from, string to)
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(from);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.ConsentAsync(candidate.Id, to, bed.Today));

        refused.Code.ShouldBe(ConflictException.ConsentTransition);
        candidate.ConsentStatus.ShouldBe(from);
        bed.Store.CandidateRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_a_date_before_the_current_consent_date_is_refused()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(ConsentStatus.Given); // given 30 days ago

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.ConsentAsync(candidate.Id, "Withdrawn", bed.Today.AddDays(-31)));

        refused.Code.ShouldBe(ConflictException.ConsentDateOrder);
        candidate.ConsentStatus.ShouldBe(ConsentStatus.Given);
        bed.Store.CandidateRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_a_change_from_an_outdated_view_is_refused_as_changed_meanwhile()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(ConsentStatus.Given);
        uint loaded = bed.Store.VersionOf(candidate);
        bed.Store.ChangeElsewhere(candidate);

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.ConsentAsync(candidate.Id, "Withdrawn", bed.Today, loaded));

        refused.Code.ShouldBe(ConflictException.CandidateChanged);
        candidate.ConsentStatus.ShouldBe(ConsentStatus.Given);
        bed.Store.CandidateRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC5_a_row_changed_between_load_and_save_is_refused_as_changed_meanwhile()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(ConsentStatus.Given);
        bed.Store.ChangedOnNextSave = true;

        ConflictException refused = await Should.ThrowAsync<ConflictException>(() => bed.ConsentAsync(candidate.Id, "Withdrawn", bed.Today));

        refused.Code.ShouldBe(ConflictException.CandidateChanged);
        bed.Store.CandidateRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC8_an_unknown_candidate_is_not_found()
    {
        var bed = new CandidateTestBed();

        await Should.ThrowAsync<NotFoundException>(() => bed.ConsentAsync(Guid.NewGuid(), "Given", bed.Today, 1));
    }
}
