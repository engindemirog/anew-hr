using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.EngineProviders.Commands.RemoveEngineProvider;

/// <summary>
/// An Administrator removes the set-up after a confirmation: the row, and the stored key with it, is deleted for good
/// (spec 0013, Requirement 2, AC-1). Engine features say "not configured" until a provider is set up again.
/// </summary>
public sealed record RemoveEngineProviderCommand(uint Version) : IRequest<EngineProviderView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class RemoveEngineProviderCommandHandler(EngineProviderManagement management) : IRequestHandler<RemoveEngineProviderCommand, EngineProviderView>
{
    public Task<EngineProviderView> Handle(RemoveEngineProviderCommand request, CancellationToken cancellationToken) =>
        management.InTransactionAsync(
            async ct =>
            {
                EngineProviderSetup setup = await management.FindCurrentAsync(request.Version, ct);
                management.Setups.Remove(setup);
                management.Record(AuditAction.EngineProviderRemoved, setup, management.Clock.GetUtcNow());
                await management.SaveAsync(AuditAction.EngineProviderRemoved, ct);
                return EngineProviderView.Of(null, management.Setups);
            },
            cancellationToken);
}
