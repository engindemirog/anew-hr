using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Security;
using AnewHr.ArchitectureTests.Planted.IntegrationRequests;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0023, AC-5, AC-6 and AC-9: the third request kind. Every integration request declares a listed permission, lives in
/// <c>Features.IntegrationApi</c> and is neither a staff nor an anonymous request; only the key-check behaviour reads the
/// presented key and sets the caller; the key hashes are compared in fixed time. Planted violations prove each rule fires.
/// </summary>
public sealed class IntegrationRequestTests
{
    private const string Feature = "AnewHr.Application.Features.IntegrationApi";
    private const string Behaviour = "AnewHr.Application.Common.Security.IntegrationRequestAuthorizationBehavior`2";
    private const string Hasher = "AnewHr.Infrastructure.Security.Sha256IntegrationKeyHasher";

    private static IReadOnlyList<Type> IntegrationRequests(IEnumerable<Type> types) =>
        [.. types.Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationRequest).IsAssignableFrom(t))];

    private static bool DeclaresListedPermission(Type request) =>
        RuntimeHelpers.GetUninitializedObject(request) is IIntegrationRequest r && Enum.IsDefined(r.Permission);

    [Fact]
    public void AC6_every_integration_request_declares_a_listed_permission_and_is_of_one_kind_only()
    {
        IReadOnlyList<Type> requests = IntegrationRequests(ApplicationAssembly.GetTypes());
        requests.Select(t => t.Name).ShouldBe(["ListIntegrationPositionsQuery", "ListIntegrationApplicationsQuery"], ignoreOrder: true);
        requests.Where(t => !DeclaresListedPermission(t)).Select(t => t.Name).ShouldBeEmpty();
        MixedKindRequests(ApplicationAssembly.GetTypes()).ShouldBeEmpty("a key and a staff token are never interchangeable");
        requests.Where(t => t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) != true).Select(t => t.Name).ShouldBeEmpty();
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IBaseRequest).IsAssignableFrom(t) && t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) == true)
            .Where(t => !typeof(IIntegrationRequest).IsAssignableFrom(t))
            .Select(t => t.Name).ShouldBeEmpty("the integration feature holds integration requests only");
    }

    [Fact]
    public void AC6_self_test_mixed_kinds_and_an_unlisted_permission_are_found()
    {
        MixedKindRequests([typeof(StaffRequestAcceptingAKey), typeof(AnonymousRequestAcceptingAKey), typeof(IntegrationRequestWithoutPermission)])
            .ShouldBe([typeof(StaffRequestAcceptingAKey), typeof(AnonymousRequestAcceptingAKey)]);
        DeclaresListedPermission(typeof(IntegrationRequestWithoutPermission)).ShouldBeFalse();
        IntegrationRequests([typeof(IntegrationRequestWithoutPermission)]).ShouldHaveSingleItem();
        UndeclaredRequests([typeof(IntegrationRequestWithoutPermission)]).ShouldBeEmpty("an integration request declares its access");
    }

    [Fact]
    public void AC5_only_the_key_check_behaviour_reads_the_presented_key_and_sets_the_caller()
    {
        UsersOf(typeof(IIntegrationCredential), "AnewHr.Application").ShouldBe([Behaviour]);
        UsersOf(typeof(IIntegrationCredential), "AnewHr.Persistence").ShouldBeEmpty();
        UsersOf(typeof(IIntegrationCredential), "AnewHr.Infrastructure").ShouldBeEmpty();
        UsersOf(typeof(IIntegrationCredential), "AnewHr.WebAPI").ShouldBe(["AnewHr.WebAPI.Security.HttpIntegrationCredential"]);
        UsersOf(typeof(IntegrationCaller), "AnewHr.").Where(t => !t.StartsWith("AnewHr.ArchitectureTests", StringComparison.Ordinal))
            .ShouldBe(["AnewHr.Application.ApplicationServiceRegistration", Behaviour], ignoreOrder: true);
    }

    [Fact]
    public void AC5_self_test_a_handler_reading_the_key_is_found()
    {
        UsersOf(typeof(IIntegrationCredential), "AnewHr.ArchitectureTests.Planted").ShouldBe([typeof(HandlerReadingTheKey).FullName!]);
    }

    [Fact]
    public void AC9_the_key_hashes_are_compared_in_fixed_time_and_the_behaviour_compares_nothing_itself()
    {
        Calls(Hasher, "FixedTimeEquals").ShouldBeTrue();
        Calls(Hasher, "SequenceEqual").ShouldBeFalse();
        Calls(Behaviour, "Matches").ShouldBeTrue("the behaviour asks the hasher");
        Calls(Behaviour, "SequenceEqual").ShouldBeFalse();
        Calls(Behaviour, "FixedTimeEquals").ShouldBeFalse();
    }

    [Fact]
    public void AC9_self_test_an_early_exit_comparison_is_found()
    {
        Calls(typeof(EarlyExitHasher).FullName!, "SequenceEqual").ShouldBeTrue();
        Calls(typeof(EarlyExitHasher).FullName!, "FixedTimeEquals").ShouldBeFalse();
    }
}
