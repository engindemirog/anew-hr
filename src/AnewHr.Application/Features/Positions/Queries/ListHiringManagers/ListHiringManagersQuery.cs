using AnewHr.Application.Common.Persistence;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Queries.ListHiringManagers;

/// <summary>
/// The hiring-manager picker of the position form: the organization's active Hiring Managers, names only,
/// no e-mail (spec 0008, Clarify; data minimization).
/// </summary>
public sealed record ListHiringManagersQuery : IRequest<ListHiringManagersResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed record ListHiringManagersResponse(IReadOnlyList<StaffMember> HiringManagers);

public sealed class ListHiringManagersQueryHandler(IStaffDirectory staff)
    : IRequestHandler<ListHiringManagersQuery, ListHiringManagersResponse>
{
    public async Task<ListHiringManagersResponse> Handle(ListHiringManagersQuery request, CancellationToken cancellationToken) =>
        new(await staff.ListActiveHiringManagersAsync(cancellationToken));
}
