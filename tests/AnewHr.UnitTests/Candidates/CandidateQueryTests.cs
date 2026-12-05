using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Applications.Queries.ListPositionApplications;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Application.Features.Candidates.Queries.ListCandidates;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.Support;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>Spec 0010, AC-4 (list and record), AC-7 (the masked applications of a position, through the row rule).</summary>
public sealed class CandidateQueryTests
{
    private static CancellationToken Ct => CandidateTestBed.Ct;

    [Fact]
    public async Task AC4_the_list_is_newest_first_with_id_name_source_consent_and_retention()
    {
        var bed = new CandidateTestBed();
        Candidate first = bed.Seed(fullName: "First");
        Candidate second = bed.Seed(ConsentStatus.NotGiven, fullName: "Second");
        Candidate third = bed.Seed(ConsentStatus.Withdrawn, retentionEndsOn: bed.Today.AddDays(-1), fullName: "Third");

        ListCandidatesResponse list = await new ListCandidatesQueryHandler(bed.Store, bed.Time).Handle(new ListCandidatesQuery(), Ct);

        list.Candidates.Select(c => c.BusinessId).ShouldBe([third.BusinessId, second.BusinessId, first.BusinessId]);
        CandidateListItem item = list.Candidates[0];
        (item.Id, item.FullName, item.Source, item.ConsentStatus, item.RetentionEndsOn, item.RetentionEnded)
            .ShouldBe((third.Id, "Third", CandidateSource.Email, ConsentStatus.Withdrawn, bed.Today.AddDays(-1), true));
        list.Candidates[1].RetentionEnded.ShouldBeFalse();
    }

    [Fact]
    public async Task AC4_the_record_shows_contact_consent_retention_and_applications_newest_first_and_the_retention_end_once_passed()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed(retentionEndsOn: bed.Today);
        Position older = bed.Positions.Seed(PositionStatus.Open, title: "Older");
        Position newer = bed.Positions.Seed(PositionStatus.Open, title: "Newer");
        await bed.AddAsync(candidate.Id, older.Id);
        bed.Time.Advance(TimeSpan.FromMinutes(5));
        await bed.AddAsync(candidate.Id, newer.Id);

        CandidateDetails details = await new GetCandidateQueryHandler(bed.Management).Handle(new GetCandidateQuery(candidate.Id), Ct);

        (details.BusinessId, details.FullName, details.Email, details.Phone).ShouldBe((candidate.BusinessId, candidate.FullName, candidate.Email, null));
        (details.ConsentStatus, details.ConsentDate, details.RetentionEndsOn, details.RetentionEnded).ShouldBe((ConsentStatus.Given, bed.Today.AddDays(-30), bed.Today, false));
        details.Applications.Select(a => a.PositionTitle).ShouldBe(["Newer", "Older"]);
        details.Applications.ShouldAllBe(a => a.Stage == ApplicationStage.Screening);

        bed.Time.Advance(TimeSpan.FromDays(1));
        (await new GetCandidateQueryHandler(bed.Management).Handle(new GetCandidateQuery(candidate.Id), Ct)).RetentionEnded.ShouldBeTrue();
        await Should.ThrowAsync<NotFoundException>(() => new GetCandidateQueryHandler(bed.Management).Handle(new GetCandidateQuery(Guid.NewGuid()), Ct));
    }

    [Fact]
    public async Task AC7_a_positions_applications_are_masked_views_and_a_hiring_manager_sees_only_positions_naming_them()
    {
        var bed = new CandidateTestBed();
        Candidate candidate = bed.Seed();
        Position hilals = bed.Positions.Seed(PositionStatus.Open, hiringManager: bed.Positions.Hilal.Id);
        Position nobodys = bed.Positions.Seed(PositionStatus.Open);
        await bed.AddAsync(candidate.Id, hilals.Id);
        await bed.AddAsync(candidate.Id, nobodys.Id);
        Task<PositionApplicationsResponse> As(FakeCurrentUser user, Guid positionId) =>
            new ListPositionApplicationsQueryHandler(new PositionVisibility(user), bed.Positions.Store, bed.Store).Handle(new ListPositionApplicationsQuery(positionId), Ct);

        PositionApplicationsResponse forHr = await As(bed.Actor, nobodys.Id);
        PositionApplicationsResponse forHilal = await As(bed.Positions.As(bed.Positions.Hilal), hilals.Id);

        forHr.Applications.ShouldHaveSingleItem().CandidateBusinessId.ShouldBe(candidate.BusinessId);
        forHilal.Applications.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            a => a.CandidateBusinessId.ShouldBe("A-0001"),
            a => a.Stage.ShouldBe(ApplicationStage.Screening),
            a => a.Masked.ShouldBeTrue(),
            a => a.AppliedAt.ShouldBe(CandidateTestBed.Start));
        await Should.ThrowAsync<NotFoundException>(() => As(bed.Positions.As(bed.Positions.Hilal), nobodys.Id));
        await Should.ThrowAsync<NotFoundException>(() => As(bed.Actor, Guid.NewGuid()));
        await Should.ThrowAsync<AccessDeniedException>(() => As(bed.As(Role.Employee), nobodys.Id));
    }
}
