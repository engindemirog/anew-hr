using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Queries.GetApplication;

/// <summary>
/// An application with its history, masked (spec 0011, Requirement 6, AC-6): HR, and the Hiring Manager its
/// position names; any other application is not found exactly as an unknown one (AC-7).
/// </summary>
public sealed record GetApplicationQuery(Guid ApplicationId) : IRequest<ApplicationView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];
}

public sealed class GetApplicationQueryHandler(PositionVisibility visibility, IPipelineRepository pipeline, ApplicationViews views)
    : IRequestHandler<GetApplicationQuery, ApplicationView>
{
    public async Task<ApplicationView> Handle(GetApplicationQuery request, CancellationToken cancellationToken) =>
        await views.ViewAsync(await pipeline.FindAsync(request.ApplicationId, visibility.Scope, cancellationToken) ?? throw new NotFoundException(), cancellationToken);
}
