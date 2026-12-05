using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.EngineProviders.Commands.ReplaceEngineKey;

/// <summary>
/// An Administrator replaces the key: the new one overwrites the old one, the last test is reset (spec 0013,
/// Requirement 2, AC-1). The answer shows the new key's last four characters only (AC-3).
/// </summary>
public sealed record ReplaceEngineKeyCommand(string ApiKey, uint Version) : IRequest<EngineProviderView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];

    /// <summary>The key never reaches a log line (Known traps, spec 0010).</summary>
    public override string ToString() => $"{nameof(ReplaceEngineKeyCommand)} {{ ApiKey = ***, Version = {Version} }}";
}

public sealed class ReplaceEngineKeyCommandValidator : AbstractValidator<ReplaceEngineKeyCommand>
{
    public ReplaceEngineKeyCommandValidator() => EngineProviderRules.Key(RuleFor(c => c.ApiKey));
}

public sealed class ReplaceEngineKeyCommandHandler(EngineProviderManagement management) : IRequestHandler<ReplaceEngineKeyCommand, EngineProviderView>
{
    public Task<EngineProviderView> Handle(ReplaceEngineKeyCommand request, CancellationToken cancellationToken) =>
        management.InTransactionAsync(
            async ct =>
            {
                EngineProviderSetup setup = await management.FindCurrentAsync(request.Version, ct);
                var key = ProviderApiKey.FromEntered(request.ApiKey);
                DateTimeOffset now = management.Clock.GetUtcNow();
                setup.ReplaceKey(management.Protect(key), key.LastFour, now, management.ActorId);
                management.Record(AuditAction.EngineKeyReplaced, setup, now);
                await management.SaveAsync(AuditAction.EngineKeyReplaced, ct);
                return EngineProviderView.Of(setup, management.Setups);
            },
            cancellationToken);
}
