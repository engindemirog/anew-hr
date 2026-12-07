using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>A7 (docs/architecture.md): spec 0002, AC-9.</summary>
public sealed class TenantFilterTests
{
    [Fact]
    public void A7_only_tenancy_bypasses_the_tenant_filter()
    {
        var rule = MustNotBypassTenantFilter(TypesIn(DomainAssembly, ApplicationAssembly, PersistenceAssembly, InfrastructureAssembly, WebApiAssembly));
        Violations(rule).ShouldBeEmpty();
    }

    [Fact]
    public void A7_rule_sees_the_sanctioned_bypass_in_tenancy()
    {
        // Guards against a rule that can never see a call: the sanctioned directories do bypass the filter, and only
        // they — sign-in (spec 0002), the setup link a person who is not signed in uses (spec 0005), and the
        // languages and texts of Setup and Sign in (spec 0006).
        Architecture.Types
            .Where(t => t.Namespace.FullName.StartsWith("AnewHr.", StringComparison.Ordinal) && !t.Namespace.FullName.StartsWith("AnewHr.ArchitectureTests", StringComparison.Ordinal))
            .Where(CallsIgnoreQueryFilters)
            .Select(t => t.FullName)
            // Spec 0023: the integration key directory is the fourth (the key check, before an organization is known).
            // Spec 0024: the webhook delivery directory is the fifth (the worker serves every organization; each delivery
            // carries its tenant, and its endpoint and event are joined on it).
            .ShouldBe(["AnewHr.Persistence.Tenancy.IntegrationKeyDirectory", "AnewHr.Persistence.Tenancy.WebhookDeliveryDirectory", "AnewHr.Persistence.Tenancy.PublicLanguageDirectory", "AnewHr.Persistence.Tenancy.SetupLinkDirectory", "AnewHr.Persistence.Tenancy.SignInDirectory"], ignoreOrder: true);
    }
}
