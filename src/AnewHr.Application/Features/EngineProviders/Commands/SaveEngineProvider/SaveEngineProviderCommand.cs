using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.EngineProviders.Commands.SaveEngineProvider;

/// <summary>
/// An Administrator sets up the organization's engine provider: provider, model and key (spec 0013, Requirement 1,
/// AC-1). Only when there is none: a set-up is changed by its own commands. The key is stored encrypted, bound to the
/// organization; the answer shows its last four characters only (AC-3).
/// </summary>
public sealed record SaveEngineProviderCommand(string Provider, string Model, string ApiKey) : IRequest<EngineProviderView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];

    /// <summary>The key never reaches a log line, MVC's Trace log of arguments included (Known traps, spec 0010).</summary>
    public override string ToString() => $"{nameof(SaveEngineProviderCommand)} {{ Provider = {Provider}, Model = {Model}, ApiKey = *** }}";
}

public sealed class SaveEngineProviderCommandValidator : AbstractValidator<SaveEngineProviderCommand>
{
    public SaveEngineProviderCommandValidator()
    {
        RuleFor(c => c.Provider)
            .Must(p => EngineProviderRules.TryParseProvider(p, out _)).WithMessage(EngineProviderRules.ProviderUnknown);
        RuleFor(c => c.Model)
            .Must((c, m) => !EngineProviderRules.TryParseProvider(c.Provider, out EngineProvider provider) || EngineModelCatalogue.Offers(provider, m))
            .WithMessage(EngineProviderRules.ModelUnknown);
        EngineProviderRules.Key(RuleFor(c => c.ApiKey));
    }
}

public sealed class SaveEngineProviderCommandHandler(EngineProviderManagement management) : IRequestHandler<SaveEngineProviderCommand, EngineProviderView>
{
    public Task<EngineProviderView> Handle(SaveEngineProviderCommand request, CancellationToken cancellationToken) =>
        management.InTransactionAsync(
            async ct =>
            {
                if (await management.FindAsync(ct) is not null)
                {
                    throw new ConflictException(ConflictException.EngineProviderExists);
                }

                EngineProviderRules.TryParseProvider(request.Provider, out EngineProvider provider);
                var key = ProviderApiKey.FromEntered(request.ApiKey);
                DateTimeOffset now = management.Clock.GetUtcNow();
                var setup = EngineProviderSetup.Create(management.TenantId, provider, request.Model, management.Protect(key), key.LastFour, now, management.ActorId);
                management.Setups.Add(setup);
                management.Record(AuditAction.EngineProviderSaved, setup, now);
                await management.SaveAsync(AuditAction.EngineProviderSaved, ct);
                return EngineProviderView.Of(setup, management.Setups);
            },
            cancellationToken);
}
