using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;
using NArchitecture.Core.Mediator;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;

namespace AnewHr.Application.Features.EngineProviders.Commands.ChangeEngineModel;

/// <summary>
/// An Administrator chooses another model of the set-up's provider; the key stays, the last test is reset (spec 0013,
/// Requirement 2, AC-1). A change from an outdated view is "changed meanwhile".
/// </summary>
public sealed record ChangeEngineModelCommand(string Model, uint Version) : IRequest<EngineProviderView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class ChangeEngineModelCommandValidator : AbstractValidator<ChangeEngineModelCommand>
{
    // The provider is the set-up's; a model no provider offers is refused here, one of another provider by the domain.
    public ChangeEngineModelCommandValidator() =>
        RuleFor(c => c.Model).Must(m => EngineModelCatalogue.Providers.Any(p => EngineModelCatalogue.Offers(p, m))).WithMessage(EngineProviderRules.ModelUnknown);
}

public sealed class ChangeEngineModelCommandHandler(EngineProviderManagement management) : IRequestHandler<ChangeEngineModelCommand, EngineProviderView>
{
    public Task<EngineProviderView> Handle(ChangeEngineModelCommand request, CancellationToken cancellationToken) =>
        management.InTransactionAsync(
            async ct =>
            {
                EngineProviderSetup setup = await management.FindCurrentAsync(request.Version, ct);
                if (!EngineModelCatalogue.Offers(setup.Provider, request.Model))
                {
                    throw new ValidationException([new ValidationExceptionModel { Property = nameof(request.Model), Errors = [EngineProviderRules.ModelUnknown] }]);
                }

                DateTimeOffset now = management.Clock.GetUtcNow();
                setup.ChangeModel(request.Model, now, management.ActorId);
                management.Record(AuditAction.EngineModelChanged, setup, now);
                await management.SaveAsync(AuditAction.EngineModelChanged, ct);
                return EngineProviderView.Of(setup, management.Setups);
            },
            cancellationToken);
}
