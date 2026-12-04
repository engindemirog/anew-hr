using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

public sealed class LayerDependencyTests
{
    [Fact]
    public void A1_Domain_depends_on_no_other_layer()
    {
        var rule = MustNotDependOn(TypesIn(DomainAssembly), TypesIn(ApplicationAssembly, PersistenceAssembly, InfrastructureAssembly, WebApiAssembly), "A1: Domain depends on nothing");
        rule.HasNoViolations(Architecture).ShouldBeTrue(Violations(rule));
    }

    [Fact]
    public void A2_Application_does_not_depend_on_Persistence_Infrastructure_or_WebApi()
    {
        var rule = MustNotDependOn(TypesIn(ApplicationAssembly), TypesIn(PersistenceAssembly, InfrastructureAssembly, WebApiAssembly), "A2: Application talks to outer layers through interfaces");
        rule.HasNoViolations(Architecture).ShouldBeTrue(Violations(rule));
    }

    [Fact]
    public void A3_no_LLM_provider_SDK_outside_Infrastructure()
    {
        var rule = MustNotUseLlmProviderSdk(TypesIn(DomainAssembly, ApplicationAssembly, PersistenceAssembly, WebApiAssembly));
        rule.HasNoViolations(Architecture).ShouldBeTrue(Violations(rule));
    }
}
