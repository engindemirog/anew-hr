using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>Spec 0010, AC-6 (adding to a position, in the handler), AC-8 (not found), AC-9 (one record, none when refused).</summary>
public sealed class AddApplicationCommandTests
{
    [Theory]
    [InlineData(ConsentStatus.Given)]
    [InlineData(ConsentStatus.NotGiven)]
    [InlineData(ConsentStatus.Withdrawn)]
    public async Task AC6_HR_adds_a_candidate_of_any_consent_to_an_open_position_in_screening_masked(ConsentStatus consent)
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(consent);
        Position position = bed.Positions.Seed(PositionStatus.Open);

        CandidateDetails details = await bed.AddAsync(candidate.Id, position.Id);

        JobApplication application = bed.Store.Applications.ShouldHaveSingleItem();
        (application.CandidateId, application.PositionId, application.Stage, application.Masked).ShouldBe((candidate.Id, position.Id, ApplicationStage.Screening, true));
        application.AppliedAt.ShouldBe(CandidateTestBed.Start);
        application.TenantId.ShouldBe(bed.TenantId);
        details.Applications.ShouldHaveSingleItem().PositionBusinessId.ShouldBe(position.BusinessId);
        ApplicationChangeRecord record = bed.Store.ApplicationRecords.ShouldHaveSingleItem();
        (record.Kind, record.ApplicationId, record.CandidateId, record.PositionId, record.NewStage).ShouldBe((ApplicationChangeKind.Created, application.Id, candidate.Id, position.Id, ApplicationStage.Screening));
        (record.ActorUserId, record.At).ShouldBe((bed.Actor.UserId!.Value, CandidateTestBed.Start));
        candidate.ConsentStatus.ShouldBe(consent); // adding touches no consent
    }

    [Fact]
    public async Task AC6_the_position_is_share_locked_before_the_application_is_inserted_and_saved()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        await bed.AddAsync(candidate.Id, position.Id);

        bed.Store.Calls.ShouldBe([$"share-lock:{position.Id}", $"insert:{position.Id}", "save"]);
        bed.Store.Transactions.ShouldBe(1);
    }

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC6_a_draft_or_closed_position_is_refused_as_not_open(PositionStatus status)
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed();
        Position position = bed.Positions.Seed(status);

        (await Should.ThrowAsync<ConflictException>(() => bed.AddAsync(candidate.Id, position.Id))).Code.ShouldBe(ConflictException.PositionNotOpen);

        bed.Store.Applications.ShouldBeEmpty();
        bed.Store.ApplicationRecords.ShouldBeEmpty();
    }

    [Fact]
    public async Task AC6_adding_a_candidate_a_second_time_to_the_same_position_is_already_applied_another_position_is_fine()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed();
        Position first = bed.Positions.Seed(PositionStatus.Open);
        Position second = bed.Positions.Seed(PositionStatus.Open);
        await bed.AddAsync(candidate.Id, first.Id);

        (await Should.ThrowAsync<ConflictException>(() => bed.AddAsync(candidate.Id, first.Id))).Code.ShouldBe(ConflictException.AlreadyApplied);
        CandidateDetails details = await bed.AddAsync(candidate.Id, second.Id);

        details.Applications.Count.ShouldBe(2);
        bed.Store.ApplicationRecords.Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC6_a_retention_end_before_today_is_refused_today_is_still_added()
    {
        var bed = new CandidateTestBed();
        Candidate ended = bed.Seed(retentionEndsOn: bed.Today.AddDays(-1));
        Candidate lastDay = bed.Seed(retentionEndsOn: bed.Today);
        Position position = bed.Positions.Seed(PositionStatus.Open);

        (await Should.ThrowAsync<ConflictException>(() => bed.AddAsync(ended.Id, position.Id))).Code.ShouldBe(ConflictException.RetentionEnded);
        (await bed.AddAsync(lastDay.Id, position.Id)).Applications.Count.ShouldBe(1);

        bed.Store.Applications.ShouldHaveSingleItem().CandidateId.ShouldBe(lastDay.Id);
    }

    [Fact]
    public async Task AC8_an_unknown_candidate_or_position_is_not_found_and_nothing_is_added()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed();
        Position position = bed.Positions.Seed(PositionStatus.Open);

        await Should.ThrowAsync<NotFoundException>(() => bed.AddAsync(Guid.NewGuid(), position.Id));
        await Should.ThrowAsync<NotFoundException>(() => bed.AddAsync(candidate.Id, Guid.NewGuid()));

        bed.Store.Applications.ShouldBeEmpty();
        bed.Store.ApplicationRecords.ShouldBeEmpty();
    }
}
