using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Queries.GetPosition;

/// <summary>
/// One position as the person may see it (spec 0008, Requirements 4 and 8): another organization's, or
/// for a Hiring Manager one that does not name them, is not found exactly as an unknown id (AC-7, AC-8).
/// </summary>
public sealed record GetPositionQuery(Guid PositionId) : IRequest<PositionDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];
}

/// <summary>
/// <see cref="Version"/> goes back with an edit, a status change or a criteria change (Requirement 7; spec
/// 0009, Requirement 6). <see cref="Criteria"/> are those on the list, in their order (spec 0009, Requirement 7).
/// </summary>
public sealed record PositionDetails(
    Guid Id,
    string BusinessId,
    string Title,
    string Unit,
    StaffMember? HiringManager,
    string PostingText,
    PositionStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    uint Version,
    IReadOnlyList<CriterionDetails> Criteria);

/// <summary>
/// One criterion as the details show it: text and note as written (BR-12c), the type by its name, and whether it was
/// accepted from an engine suggestion (spec 0014: "From engine suggestion", shown to everyone who sees the criteria).
/// </summary>
public sealed record CriterionDetails(Guid Id, string Text, CriterionType Type, string Note, bool FromSuggestion);

public sealed class GetPositionQueryHandler(PositionManagement management)
    : IRequestHandler<GetPositionQuery, PositionDetails>
{
    public async Task<PositionDetails> Handle(GetPositionQuery request, CancellationToken cancellationToken) =>
        await management.DetailsAsync(await management.FindAsync(request.PositionId, cancellationToken), cancellationToken);
}
