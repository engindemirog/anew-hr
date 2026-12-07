using AnewHr.Application.Common.Security;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// The forbidden dependencies of docs/architecture.md as reusable rules. The real tests apply them
/// to the product's layers; the self-tests apply the same rules to planted violations, so a rule
/// that can never fail is caught (spec 0001, AC-7).
/// </summary>
public static class ArchitectureRules
{
    public static readonly Assembly DomainAssembly = Assembly.Load("AnewHr.Domain");
    public static readonly Assembly ApplicationAssembly = Assembly.Load("AnewHr.Application");
    public static readonly Assembly PersistenceAssembly = Assembly.Load("AnewHr.Persistence");
    public static readonly Assembly InfrastructureAssembly = Assembly.Load("AnewHr.Infrastructure");
    public static readonly Assembly WebApiAssembly = Assembly.Load("AnewHr.WebAPI");

    public static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(DomainAssembly, ApplicationAssembly, PersistenceAssembly, InfrastructureAssembly, WebApiAssembly, typeof(ArchitectureRules).Assembly)
        .Build();

    /// <summary>Namespaces of LLM provider SDKs that only Infrastructure may use (A3).</summary>
    public const string LlmProviderNamespacePattern = @"^(OpenAI|Azure\.AI\.OpenAI|OllamaSharp|Anthropic)(\..*)?$";

    public static IObjectProvider<IType> TypesIn(params Assembly[] assemblies) =>
        Types().That().ResideInAssembly(assemblies[0], assemblies[1..]).As(string.Join(", ", assemblies.Select(a => a.GetName().Name)));

    public static IObjectProvider<IType> TypesInNamespace(string ns) =>
        Types().That().ResideInNamespaceMatching("^" + System.Text.RegularExpressions.Regex.Escape(ns) + @"(\..*)?$").As(ns);

    public static IArchRule MustNotDependOn(IObjectProvider<IType> from, IObjectProvider<IType> forbidden, string rule) =>
        Types().That().Are(from).Should().NotDependOnAny(forbidden).Because(rule).WithoutRequiringPositiveResults();

    public static IArchRule MustNotUseLlmProviderSdk(IObjectProvider<IType> from) =>
        Types().That().Are(from).Should()
            // Types(true): SDK types live in assemblies the architecture never loads (referenced types).
            .NotDependOnAny(Types(true).That().ResideInNamespaceMatching(LlmProviderNamespacePattern))
            .Because("A3: LLM provider SDKs are used only from Infrastructure")
            .WithoutRequiringPositiveResults();

    /// <summary>A7: only the Tenancy namespaces may bypass the tenant filter (BR-09).</summary>
    public static IArchRule MustNotBypassTenantFilter(IObjectProvider<IType> from) =>
        Types().That().Are(from).And().DoNotResideInNamespaceMatching(@"(^|\.)Tenancy(\..*)?$").Should()
            // A custom condition over call dependencies: MethodMembers() holds only loaded assemblies and
            // EF Core is not loaded, so NotCallAny(MethodMembers()...) would never fire (self-test).
            .FollowCustomCondition(
                type => !CallsIgnoreQueryFilters(type),
                "not call IgnoreQueryFilters",
                "calls IgnoreQueryFilters")
            .Because("A7: IgnoreQueryFilters drops the tenant filter; it is allowed only inside Tenancy")
            .WithoutRequiringPositiveResults();

    public static bool CallsIgnoreQueryFilters(IType type) =>
        type.Dependencies.OfType<MethodCallDependency>().Any(d => d.TargetMember.Name.StartsWith("IgnoreQueryFilters", StringComparison.Ordinal));

    /// <summary>
    /// Spec 0023, AC-6: requests of more than one kind — an integration request that is also a staff (secured) or an
    /// anonymous request. A key and a staff token are never interchangeable, so each request is exactly one kind.
    /// </summary>
    public static IReadOnlyList<Type> MixedKindRequests(IEnumerable<Type> candidates) =>
        candidates
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationRequest).IsAssignableFrom(t))
            .Where(t => typeof(ISecuredRequest).IsAssignableFrom(t) || typeof(IAnonymousRequest).IsAssignableFrom(t))
            .ToList();

    /// <summary>Product and planted types (by full name) that use <paramref name="target"/> at all — a field, a parameter, a call.</summary>
    public static IReadOnlyList<string> UsersOf(Type target, string namespacePrefix) =>
        [.. Architecture.Types
            .Where(t => t.FullName.StartsWith(namespacePrefix, StringComparison.Ordinal) && t.FullName != target.FullName)
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == target.FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()];

    /// <summary>Whether a type (or its nested closures) calls a method whose name starts with <paramref name="method"/>.</summary>
    public static bool Calls(string typeFullName, string method) =>
        Architecture.Types
            .Where(t => t.FullName == typeFullName || t.FullName.StartsWith(typeFullName + "+", StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies.OfType<MethodCallDependency>())
            .Any(d => d.TargetMember.Name.StartsWith(method, StringComparison.Ordinal));

    /// <summary>Default deny: request types that neither declare access nor are marked anonymous.</summary>
    public static IReadOnlyList<Type> UndeclaredRequests(IEnumerable<Type> candidates) =>
        candidates
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IBaseRequest).IsAssignableFrom(t))
            .Where(t => !typeof(ISecuredRequest).IsAssignableFrom(t) && !typeof(IAnonymousRequest).IsAssignableFrom(t) && !typeof(IIntegrationRequest).IsAssignableFrom(t))
            .ToList();

    public static string Violations(IArchRule rule) =>
        string.Join(Environment.NewLine, rule.Evaluate(Architecture).Where(r => !r.Passed).Select(r => r.Description));
}
