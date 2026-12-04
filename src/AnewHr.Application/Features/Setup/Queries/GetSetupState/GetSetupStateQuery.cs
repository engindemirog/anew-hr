using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Setup.Queries.GetSetupState;

/// <summary>Whether the installation still needs its one-time setup (spec 0002, Requirement 1).</summary>
public sealed record GetSetupStateQuery : IRequest<GetSetupStateResponse>, IAnonymousRequest;

public sealed record GetSetupStateResponse(bool SetupRequired);

public sealed class GetSetupStateQueryHandler(ITenantRepository tenants) : IRequestHandler<GetSetupStateQuery, GetSetupStateResponse>
{
    public async Task<GetSetupStateResponse> Handle(GetSetupStateQuery request, CancellationToken cancellationToken) =>
        new(!await tenants.AnyAsync(cancellationToken));
}
