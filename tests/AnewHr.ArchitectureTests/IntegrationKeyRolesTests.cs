using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Security;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>Spec 0023, AC-1 and AC-2 (the pattern of <see cref="EngineProviderRolesTests"/>): key management is for Administrators only.</summary>
public sealed class IntegrationKeyRolesTests
{
    private const string Feature = "AnewHr.Application.Features.IntegrationKeys";

    private static IReadOnlyList<Type> Requests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    [Fact]
    public void AC1_every_key_management_request_declares_exactly_the_administrator_role_and_none_takes_a_key_or_is_anonymous()
    {
        var declared = Requests().ToDictionary(t => t.Name, t => RuntimeHelpers.GetUninitializedObject(t) is ISecuredRequest secured ? secured.Roles : null);

        declared.Where(d => d.Value is null).Select(d => d.Key).ShouldBeEmpty();
        declared.Where(d => d.Value is not [Roles.Admin]).Select(d => d.Key).ShouldBeEmpty();
        Requests().ShouldAllBe(t => !typeof(IAnonymousRequest).IsAssignableFrom(t) && !typeof(IIntegrationRequest).IsAssignableFrom(t));
    }

    [Fact]
    public void The_scan_sees_every_key_management_request()
    {
        Requests().Select(t => t.Name).ShouldBe(["CreateIntegrationKeyCommand", "RevokeIntegrationKeyCommand", "ListIntegrationKeysQuery"], ignoreOrder: true);
    }
}
