using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Features.EngineProviders;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Security;
using Assembly = System.Reflection.Assembly;
using ArchUnitNET.Domain.Dependencies;
using Shouldly;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Architecture rule A9 (spec 0013, AC-6; S2, S7; ADR-0004): the prompt boundary is a type.
/// <list type="bullet">
/// <item>A prompt input (<see cref="IPromptInput"/>) holds only <see cref="PromptText"/>, numbers, <c>bool</c>, enums,
/// other prompt inputs and lists of these: no <c>string</c>, date, id or entity, and no member named like identity
/// data, whatever its type.</item>
/// <item>Only the gateway and the provider adapters reach a chat client (Microsoft.Extensions.AI); only the adapters
/// in <c>AnewHr.Infrastructure.Engine</c> reach a provider SDK (A3 narrowed).</item>
/// <item>The provider key is revealed only by the key protector and the adapter.</item>
/// </list>
/// Each rule reports its planted violation (<c>Planted.PromptBoundary</c>), so a rule that can never fail is caught.
/// </summary>
public sealed class PromptBoundaryTests
{
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.PromptBoundary";

    /// <summary>Whole words of a member name that name identity or contact data (S2).</summary>
    private static readonly Regex IdentityWord = new(
        "^(name|names|email|mail|phone|telephone|mobile|consent|birth|birthday|birthdate|age|gender|sex|photo|picture|address|nationality|identity|tckn|ssn|surname)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Assembly[] Product =
        [DomainAssembly, ApplicationAssembly, PersistenceAssembly, InfrastructureAssembly, WebApiAssembly];

    private static IEnumerable<Type> PromptInputs(params Assembly[] assemblies) =>
        assemblies.SelectMany(a => a.GetTypes()).Where(t => typeof(IPromptInput).IsAssignableFrom(t) && t != typeof(IPromptInput));

    /// <summary>Every member of <paramref name="input"/> outside the boundary, as "Type.Member: why".</summary>
    internal static IReadOnlyList<string> Violations(Type input)
    {
        List<string> found = [];
        if (!input.IsSealed)
        {
            found.Add($"{input.Name}: a prompt input is sealed (a subtype could add any member)");
        }

        IEnumerable<(string Name, Type Type)> members =
            input.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(p => (p.Name, p.PropertyType))
                .Concat(input.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(f => !f.Name.Contains("k__BackingField", StringComparison.Ordinal)).Select(f => (f.Name, f.FieldType)));
        foreach ((string name, Type type) in members.Where(m => m.Name != "EqualityContract"))
        {
            string[] words = Regex.Split(name, "(?<=[a-z0-9])(?=[A-Z])|_");
            if (words.Any(IdentityWord.IsMatch))
            {
                found.Add($"{input.Name}.{name}: named like identity data");
            }

            if (Why(type) is { } why)
            {
                found.Add($"{input.Name}.{name}: {why}");
            }
        }

        return found;
    }

    private static string? Why(Type type)
    {
        Type plain = Nullable.GetUnderlyingType(type) ?? type;
        if (plain == typeof(PromptText) || plain == typeof(bool) || plain.IsEnum || typeof(IPromptInput).IsAssignableFrom(plain)
            || plain == typeof(int) || plain == typeof(long) || plain == typeof(short) || plain == typeof(byte)
            || plain == typeof(decimal) || plain == typeof(double) || plain == typeof(float))
        {
            return null;
        }

        if (plain == typeof(string) || plain == typeof(char))
        {
            return "free text (only PromptText from a listed source)";
        }

        if (plain == typeof(DateTime) || plain == typeof(DateTimeOffset) || plain == typeof(DateOnly) || plain == typeof(TimeOnly))
        {
            return "a date";
        }

        if (plain == typeof(Guid))
        {
            return "an id";
        }

        Type? element = plain.IsArray ? plain.GetElementType()
            : plain.IsGenericType && typeof(IEnumerable).IsAssignableFrom(plain) && plain.GetGenericArguments() is [var only] ? only
            : null;
        if (element is not null)
        {
            return Why(element) is { } inner ? $"a list of {inner}" : null;
        }

        return plain.Assembly == DomainAssembly ? "a domain entity or value" : $"a {plain.Name}, not a permitted prompt part";
    }

    [Fact]
    public void A9_every_prompt_input_of_the_product_holds_only_permitted_parts()
    {
        PromptInputs(Product).SelectMany(Violations).ShouldBeEmpty();
    }

    [Fact]
    public void A9_self_test_each_planted_prompt_input_is_reported_for_its_violation()
    {
        Dictionary<string, IReadOnlyList<string>> planted = PromptInputs(typeof(PromptBoundaryTests).Assembly)
            .Where(t => t.Namespace == PlantedNamespace).ToDictionary(t => t.Name, Violations);

        planted["PermittedInput"].ShouldBeEmpty();
        planted["InputWithString"].ShouldBe(["InputWithString.Summary: free text (only PromptText from a listed source)"]);
        planted["InputWithDate"].ShouldBe(["InputWithDate.AppliedOn: a date"]);
        planted["InputWithTimestamp"].ShouldBe(["InputWithTimestamp.ConsentGivenAt: named like identity data", "InputWithTimestamp.ConsentGivenAt: a date"]);
        planted["InputWithId"].ShouldBe(["InputWithId.CandidateId: an id"]);
        planted["InputWithEntity"].ShouldBe(["InputWithEntity.Candidate: a domain entity or value"]);
        planted["InputWithListOfStrings"].ShouldBe(["InputWithListOfStrings.Notes: a list of free text (only PromptText from a listed source)"]);
        planted["InputWithIdentityNames"].ShouldBe(
            ["InputWithIdentityNames.FullName: named like identity data", "InputWithIdentityNames.Email: named like identity data", "InputWithIdentityNames.Phone: named like identity data",
             "InputWithIdentityNames.BirthYear: named like identity data", "InputWithIdentityNames.Age: named like identity data", "InputWithIdentityNames.Gender: named like identity data",
             "InputWithIdentityNames.Photo: named like identity data"],
            ignoreOrder: true);
        planted["OpenInput"].ShouldBe(["OpenInput: a prompt input is sealed (a subtype could add any member)"]);
    }

    [Fact]
    public void A9_words_that_merely_contain_an_identity_word_are_not_reported()
    {
        Violations(typeof(Planted.PromptBoundary.PermittedInput)).ShouldBeEmpty("Stage, Language, Usage, Coverage hold 'age' only inside a word");
    }

    /// <summary>The outermost types of <paramref name="assemblies"/> that depend on Microsoft.Extensions.AI.</summary>
    private static IReadOnlyList<string> ChatClientUsers(params string[] assemblies) =>
        [.. Architecture.Types
            .Where(t => assemblies.Any(a => t.Assembly.FullName.StartsWith(a, StringComparison.Ordinal)))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName.StartsWith("Microsoft.Extensions.AI.", StringComparison.Ordinal)))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    [Fact]
    public void A9_only_the_gateway_and_the_provider_adapters_reach_a_chat_client()
    {
        ChatClientUsers("AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.WebAPI")
            .ShouldBe(new[] { typeof(EngineGateway), typeof(IEngineProviderAdapter) }.Select(t => t.FullName!).Order());
        ChatClientUsers("AnewHr.Infrastructure").ShouldAllBe(t => t.StartsWith("AnewHr.Infrastructure.Engine.", StringComparison.Ordinal));
    }

    [Fact]
    public void A9_self_test_a_planted_chat_client_user_is_reported()
    {
        ChatClientUsers("AnewHr.ArchitectureTests").ShouldContain($"{PlantedNamespace}.HandlerCallingAChatClient");
    }

    [Fact]
    public void A3_narrowed_only_the_engine_adapters_use_a_provider_SDK_in_Infrastructure()
    {
        var outside = MustNotUseLlmProviderSdk(Types().That().ResideInAssembly(InfrastructureAssembly).And().DoNotResideInNamespaceMatching(@"^AnewHr\.Infrastructure\.Engine(\..*)?$").As("Infrastructure outside Engine"));
        outside.HasNoViolations(Architecture).ShouldBeTrue(ArchitectureRules.Violations(outside));

        // The rule bites on real code: applied to the Engine namespace it reports the adapter.
        var engine = MustNotUseLlmProviderSdk(TypesInNamespace("AnewHr.Infrastructure.Engine"));
        ArchitectureRules.Violations(engine).ShouldContain(nameof(AnthropicProviderAdapter));
    }

    /// <summary>The outermost types of <paramref name="assembly"/> that call <see cref="ProviderApiKey.Reveal"/>.</summary>
    private static IReadOnlyList<string> KeyRevealers(string assembly) =>
        [.. Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith(assembly, StringComparison.Ordinal))
            .Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d =>
                d.TargetMember.DeclaringType.FullName == typeof(ProviderApiKey).FullName && d.TargetMember.Name.StartsWith(nameof(ProviderApiKey.Reveal) + "(", StringComparison.Ordinal)))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    [Fact]
    public void S7_the_provider_key_is_revealed_only_by_the_key_protector_and_the_adapter()
    {
        string[] product = [.. new[] { "AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI" }.SelectMany(KeyRevealers).Order()];

        product.ShouldBe(new[] { typeof(AesGcmProviderKeyProtector), typeof(AnthropicProviderAdapter) }.Select(t => t.FullName!).Order());
        KeyRevealers("AnewHr.ArchitectureTests").ShouldBe([$"{PlantedNamespace}.HandlerRevealingTheKey"]);
    }

    [Fact]
    public void The_engine_provider_management_is_not_a_chat_client_user()
    {
        ChatClientUsers("AnewHr.Application").ShouldNotContain(typeof(EngineProviderManagement).FullName!);
    }
}
