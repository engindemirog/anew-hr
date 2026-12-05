using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Applications.Queries.ListPositionApplications;

/// <summary>
/// A position's applications, masked (spec 0010, Requirement 7, AC-7): everyone who may see the position — HR,
/// and the Hiring Manager it names — sees them; the position is read through the row rule of spec 0008, so a
/// position not naming a Hiring Manager is not found exactly as an unknown one. Administrators and Employees
/// are refused (Requirement 8).
/// </summary>
public sealed record ListPositionApplicationsQuery(Guid PositionId) : IRequest<PositionApplicationsResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];
}

public sealed record PositionApplicationsResponse(IReadOnlyList<MaskedApplicationView> Applications);

public sealed class ListPositionApplicationsQueryHandler(PositionVisibility visibility, IPositionRepository positions, IApplicationRepository applications)
    : IRequestHandler<ListPositionApplicationsQuery, PositionApplicationsResponse>
{
    public async Task<PositionApplicationsResponse> Handle(ListPositionApplicationsQuery request, CancellationToken cancellationToken)
    {
        // The tenant filter (A7) and the row rule (spec 0008, Requirement 8) in the query itself.
        _ = await positions.FindAsync(request.PositionId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        return new PositionApplicationsResponse(await applications.ListMaskedForPositionAsync(request.PositionId, cancellationToken));
    }
}
