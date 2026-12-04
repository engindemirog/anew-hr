using AnewHr.ArchitectureTests.Planted.Requests;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>Each architecture rule reports a planted violation (spec 0001, AC-7).</summary>
public sealed class ArchitectureRuleSelfTests
{
    private const string Planted = "AnewHr.ArchitectureTests.Planted";

    [Fact]
    public void A1_rule_reports_a_domain_type_that_uses_persistence()
    {
        var rule = MustNotDependOn(TypesInNamespace($"{Planted}.DomainLayer"), TypesIn(ApplicationAssembly, PersistenceAssembly, InfrastructureAssembly, WebApiAssembly), "A1");
        rule.HasNoViolations(Architecture).ShouldBeFalse();
        Violations(rule).ShouldContain("EntityUsingPersistence");
    }

    [Fact]
    public void A2_rule_reports_an_application_type_that_uses_web_api()
    {
        var rule = MustNotDependOn(TypesInNamespace($"{Planted}.ApplicationLayer"), TypesIn(PersistenceAssembly, InfrastructureAssembly, WebApiAssembly), "A2");
        rule.HasNoViolations(Architecture).ShouldBeFalse();
        Violations(rule).ShouldContain("HandlerUsingWebApi");
    }

    [Fact]
    public void A3_rule_reports_a_type_that_uses_an_LLM_provider_SDK()
    {
        var rule = MustNotUseLlmProviderSdk(TypesInNamespace($"{Planted}.ApplicationLayer"));
        rule.HasNoViolations(Architecture).ShouldBeFalse();
        Violations(rule).ShouldContain("HandlerUsingLlmSdk");
    }

    [Fact]
    public void A7_rule_reports_a_tenant_filter_bypass_outside_tenancy()
    {
        var rule = MustNotBypassTenantFilter(TypesInNamespace($"{Planted}.PersistenceLayer"));
        rule.HasNoViolations(Architecture).ShouldBeFalse();
        Violations(rule).ShouldContain("RepositoryBypassingTenantFilter");
    }

    [Fact]
    public void A7_rule_does_not_exempt_a_namespace_that_merely_contains_tenancy()
    {
        var rule = MustNotBypassTenantFilter(TypesInNamespace($"{Planted}.MultiTenancyHelpers"));
        rule.HasNoViolations(Architecture).ShouldBeFalse();
        Violations(rule).ShouldContain("HelperBypassingTenantFilter");
    }

    [Fact]
    public void Default_deny_reports_a_request_without_declared_access()
    {
        UndeclaredRequests([typeof(UndeclaredRequest), typeof(AnonymousRequest)])
            .ShouldBe([typeof(UndeclaredRequest)]);
    }
}
