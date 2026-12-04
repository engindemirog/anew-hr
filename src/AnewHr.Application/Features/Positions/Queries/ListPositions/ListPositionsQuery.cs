using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Queries.ListPositions;

/// <summary>
/// The organization's positions, newest first (spec 0008, Requirement 4); for a Hiring Manager only those
/// naming them (Requirement 8).
/// </summary>
public sealed record ListPositionsQuery : IRequest<ListPositionsResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];
}

public sealed record ListPositionsResponse(IReadOnlyList<PositionListItem> Positions);

public sealed record PositionListItem(Guid Id, string BusinessId, string Title, string Unit, StaffMember? HiringManager, PositionStatus Status, DateTimeOffset CreatedAt);

public sealed class ListPositionsQueryHandler(PositionVisibility visibility, IPositionRepository positions, IStaffDirectory staff)
    : IRequestHandler<ListPositionsQuery, ListPositionsResponse>
{
    public async Task<ListPositionsResponse> Handle(ListPositionsQuery request, CancellationToken cancellationToken)
    {
        // The tenant filter (A7) keeps the list to the organization; the row rule to what the person may see.
        IReadOnlyList<Position> all = await positions.ListAsync(visibility.Scope, cancellationToken);
        Guid[] named = all.Where(p => p.HiringManagerUserId is not null).Select(p => p.HiringManagerUserId!.Value).Distinct().ToArray();
        IReadOnlyDictionary<Guid, string> names = named.Length == 0 ? new Dictionary<Guid, string>() : await staff.FullNamesAsync(named, cancellationToken);
        return new ListPositionsResponse(all.Select(p => new PositionListItem(
            p.Id, p.BusinessId, p.Title, p.Unit, HiringManager(p, names), p.Status, p.CreatedAt)).ToList());
    }

    private static StaffMember? HiringManager(Position position, IReadOnlyDictionary<Guid, string> names) =>
        position.HiringManagerUserId is { } id && names.TryGetValue(id, out string? name) ? new StaffMember(id, name) : null;
}
