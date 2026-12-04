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

/// <summary><see cref="Version"/> goes back with an edit or a status change (Requirement 7).</summary>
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
    uint Version);

public sealed class GetPositionQueryHandler(PositionManagement management)
    : IRequestHandler<GetPositionQuery, PositionDetails>
{
    public async Task<PositionDetails> Handle(GetPositionQuery request, CancellationToken cancellationToken)
    {
        Position position = await management.FindAsync(request.PositionId, cancellationToken);
        return new PositionDetails(
            position.Id,
            position.BusinessId,
            position.Title,
            position.Unit,
            await management.HiringManagerOfAsync(position, cancellationToken),
            position.PostingText,
            position.Status,
            position.CreatedAt,
            position.OpenedAt,
            position.ClosedAt,
            management.VersionOf(position));
    }
}
