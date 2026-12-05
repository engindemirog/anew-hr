using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Security;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>Spec 0013, AC-5 (the pattern of <see cref="LanguageManagementRolesTests"/>): every engine provider request is for Administrators only.</summary>
public sealed class EngineProviderRolesTests
{
    private const string Feature = "AnewHr.Application.Features.EngineProviders";

    private static IReadOnlyList<Type> Requests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    [Fact]
    public void AC5_every_engine_provider_request_declares_exactly_the_administrator_role_and_none_is_anonymous()
    {
        var declared = Requests().ToDictionary(t => t.Name, t => RuntimeHelpers.GetUninitializedObject(t) is ISecuredRequest secured ? secured.Roles : null);

        declared.Where(d => d.Value is null).Select(d => d.Key).ShouldBeEmpty();
        declared.Where(d => d.Value is not [Roles.Admin]).Select(d => d.Key).ShouldBeEmpty();
        Requests().ShouldAllBe(t => !typeof(IAnonymousRequest).IsAssignableFrom(t));
    }

    [Fact]
    public void The_scan_sees_every_engine_provider_request()
    {
        Requests().Select(t => t.Name).ShouldBe(
            ["GetEngineProviderQuery", "SaveEngineProviderCommand", "ChangeEngineModelCommand", "ReplaceEngineKeyCommand", "RemoveEngineProviderCommand", "TestEngineConnectionCommand"],
            ignoreOrder: true);
    }
}
