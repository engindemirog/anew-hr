using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Queries.ListCandidates;

/// <summary>The organization's candidates, newest first (spec 0010, Requirement 4); HR only (Requirement 8).</summary>
public sealed record ListCandidatesQuery : IRequest<ListCandidatesResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed record ListCandidatesResponse(IReadOnlyList<CandidateListItem> Candidates);

public sealed record CandidateListItem(Guid Id, string BusinessId, string FullName, CandidateSource Source, ConsentStatus ConsentStatus, DateOnly RetentionEndsOn, bool RetentionEnded)
{
    /// <summary>Personal data: a log line names the candidate by business id only (AC-9).</summary>
    public override string ToString() => $"{nameof(CandidateListItem)} {{ Id = {Id}, BusinessId = {BusinessId} }}";
}

public sealed class ListCandidatesQueryHandler(ICandidateRepository candidates, TimeProvider timeProvider)
    : IRequestHandler<ListCandidatesQuery, ListCandidatesResponse>
{
    public async Task<ListCandidatesResponse> Handle(ListCandidatesQuery request, CancellationToken cancellationToken)
    {
        DateOnly today = CandidateDates.Today(timeProvider);
        IReadOnlyList<Candidate> all = await candidates.ListAsync(cancellationToken);
        return new ListCandidatesResponse(all.Select(c => new CandidateListItem(
            c.Id, c.BusinessId, c.FullName, c.Source, c.ConsentStatus, c.RetentionEndsOn, c.RetentionEnded(today))).ToList());
    }
}
