using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Engine;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;

/// <summary>
/// The Engine provider screen (spec 0013, Requirement 1): the organization's set-up, or none, and what can be chosen.
/// The key appears only as its last four characters (AC-3). Administrators only (AC-5).
/// </summary>
public sealed record GetEngineProviderQuery : IRequest<EngineProviderView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary>A provider the product offers, its models in order, the first being the default.</summary>
public sealed record EngineProviderChoice(EngineProvider Provider, IReadOnlyList<string> Models, string DefaultModel);

/// <param name="KeyLastFour">The last four characters of the key: all that is ever shown of it again.</param>
public sealed record EngineProviderSetupView(
    EngineProvider Provider,
    string Model,
    string KeyLastFour,
    ConnectionTestOutcome? LastTestOutcome,
    DateTimeOffset? LastTestedAt,
    DateTimeOffset UpdatedAt,
    uint Version)
{
    public override string ToString() => $"{nameof(EngineProviderSetupView)} {{ Provider = {Provider}, Model = {Model}, Version = {Version} }}";
}

public sealed record EngineProviderView(bool Configured, EngineProviderSetupView? Setup, IReadOnlyList<EngineProviderChoice> Choices)
{
    public static IReadOnlyList<EngineProviderChoice> Catalogue { get; } =
        [.. EngineModelCatalogue.Providers.Select(p => new EngineProviderChoice(p, EngineModelCatalogue.ModelsOf(p), EngineModelCatalogue.DefaultModelOf(p)))];

    public static EngineProviderView Of(EngineProviderSetup? setup, IEngineProviderSetupRepository setups) =>
        new(
            setup is not null,
            setup is null ? null : new EngineProviderSetupView(setup.Provider, setup.Model, setup.KeyLastFour, setup.LastTestOutcome, setup.LastTestedAt, setup.UpdatedAt, setups.VersionOf(setup)),
            Catalogue);
}

public sealed class GetEngineProviderQueryHandler(IEngineProviderSetupRepository setups) : IRequestHandler<GetEngineProviderQuery, EngineProviderView>
{
    public async Task<EngineProviderView> Handle(GetEngineProviderQuery request, CancellationToken cancellationToken) =>
        EngineProviderView.Of(await setups.FindAsync(cancellationToken), setups);
}
