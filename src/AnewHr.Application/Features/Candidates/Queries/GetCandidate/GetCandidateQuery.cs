using AnewHr.Application.Features.Applications;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Queries.GetCandidate;

/// <summary>
/// A candidate's record (spec 0010, Requirement 4): HR Specialists and HR Managers only (Requirement 8). The
/// Hiring Manager never sees it. Another organization's candidate is not found.
/// </summary>
public sealed record GetCandidateQuery(Guid CandidateId) : IRequest<CandidateDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

/// <summary>
/// <see cref="Version"/> goes back with a consent change (Requirement 5). <see cref="RetentionEnded"/> is
/// computed for today's UTC date. Applications newest first. <see cref="AddedByImport"/>: created by a CSV import (spec 0022).
/// </summary>
public sealed record CandidateDetails(
    Guid Id,
    string BusinessId,
    string FullName,
    string? Email,
    string? Phone,
    CandidateSource Source,
    ConsentStatus ConsentStatus,
    DateOnly? ConsentDate,
    DateOnly RetentionEndsOn,
    bool RetentionEnded,
    DateTimeOffset CreatedAt,
    uint Version,
    IReadOnlyList<CandidateApplication> Applications,
    bool AddedByImport)
{
    /// <summary>Personal data: a log line names the candidate by business id only (AC-9).</summary>
    public override string ToString() => $"{nameof(CandidateDetails)} {{ Id = {Id}, BusinessId = {BusinessId} }}";
}

public sealed class GetCandidateQueryHandler(CandidateManagement management)
    : IRequestHandler<GetCandidateQuery, CandidateDetails>
{
    public async Task<CandidateDetails> Handle(GetCandidateQuery request, CancellationToken cancellationToken) =>
        await management.DetailsAsync(await management.FindAsync(request.CandidateId, cancellationToken), cancellationToken);
}
