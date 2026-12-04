using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

public sealed class DefaultDenyTests
{
    [Fact]
    public void Every_request_declares_its_access_or_is_marked_anonymous()
    {
        IReadOnlyList<Type> undeclared = UndeclaredRequests(ApplicationAssembly.GetTypes());
        undeclared.ShouldBeEmpty("default deny (docs/security.md): implement ISecuredRequest or IAnonymousRequest");
    }

    [Fact]
    public void The_scan_sees_the_product_requests()
    {
        // Guards against a scan that silently finds nothing (e.g. the wrong assembly).
        ApplicationAssembly.GetTypes().Count(t => typeof(NArchitecture.Core.Mediator.IBaseRequest).IsAssignableFrom(t) && t.IsClass)
            .ShouldBeGreaterThan(0);
    }
}
