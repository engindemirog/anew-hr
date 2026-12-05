using System.Collections;
using System.Reflection;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Engine.Tasks;
using AnewHr.Application.Features.Criteria.Suggestions;
using AnewHr.Application.Features.EngineProviders;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Security;
using ArchUnitNET.Domain.Dependencies;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Architecture rule A9 (spec 0013, AC-6; S2, S7; ADR-0004): the prompt boundary is a type.
/// <list type="bullet">
/// <item>A prompt input (<see cref="IPromptInput"/>) holds only <see cref="PromptText"/>, numbers, <c>bool</c>, enums,
/// other prompt inputs and lists of these: no <c>string</c>, date, id or entity, and no member named like identity
/// data, whatever its type.</item>
/// <item>Only the gateway and the provider adapters reach a chat client (Microsoft.Extensions.AI); only the adapters
/// in <c>AnewHr.Infrastructure.Engine</c> reach a provider SDK (A3 narrowed).</item>
/// <item>An engine task's instructions are fixed product text: a task is built only by the static initializer of a
/// static class in <c>AnewHr.Application.Common.Engine.Tasks</c>, from literals, into <c>static readonly</c> fields.</item>
/// <item>The provider key is revealed only by the key protector and the adapter.</item>
/// </list>
/// Each rule reports its planted violation (<c>Planted.PromptBoundary</c>), so a rule that can never fail is caught.
/// </summary>
public sealed class PromptBoundaryTests
{
    private const string PlantedNamespace = "AnewHr.ArchitectureTests.Planted.PromptBoundary";

    /// <summary>
    /// Stems that name identity or contact data (S2), looked for anywhere inside the lower-cased member name, so a name
    /// run together (<c>Fullname</c>, <c>Phonenumber</c>, <c>Birthyear</c>, <c>Yob</c>) is caught as well as a camel-case
    /// one (spec 0013, fix round 1: review L-2, VERIFY L-4). "name" covers fullname, firstname, lastname, username and
    /// surname; "phone" telephone; "birth" birthday and birthdate; "mail" email. Fix round 2 (review L-1) adds a national
    /// id and the protected characteristics: "national" (nationality, national id), "religio" (religion, religious),
    /// "marri" (married, marriage — "marital" alone misses them), "postal" beside "postcode", "pregnan" and "disab"
    /// (pregnant, pregnancy, disability, disabled). "disab" and "health" also match disable(d) and healthy: kept strict
    /// on purpose, as a prompt input describes a candidate or a position, never a switch or a system's state.
    /// </summary>
    private static readonly string[] IdentityStems =
        ["name", "mail", "phone", "mobile", "birth", "dob", "yob", "age", "gender", "sex", "photo", "picture", "address",
         "national", "identity", "tckn", "ssn", "consent", "passport", "citizen", "idnumber", "postcode", "postal", "zip",
         "religio", "ethnic", "race", "marital", "marri", "pregnan", "disab", "health"];

    /// <summary>
    /// Ordinary words that merely contain a stem; taken out of the lower-cased name before the stems are looked for.
    /// "image" is not one (review round 2, Info-2): a candidate's image is a photo. "trace", "grace" and "brace" (also in
    /// embrace) hold "race". "international" is not one (review round 3, Low-1): taken out, it would also take out the
    /// "national" of a member such as InternationalId or IsInternational, which describe a candidate's nationality.
    /// </summary>
    private static readonly string[] OrdinaryWords =
        ["stage", "language", "usage", "coverage", "percentage", "average", "message", "page", "manage", "package", "storage", "leverage",
         "trace", "grace", "brace"];

    internal static bool NamedLikeIdentity(string memberName)
    {
        string lower = memberName.ToLowerInvariant();
        foreach (string word in OrdinaryWords)
        {
            lower = lower.Replace(word, "|", StringComparison.Ordinal);
        }

        return IdentityStems.Any(stem => lower.Contains(stem, StringComparison.Ordinal));
    }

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
            if (NamedLikeIdentity(name))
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

    /// <summary>Spec 0014, AC-2: the converter's prompt input is found among the product's and is one posting text.</summary>
    [Fact]
    public void A9_the_converter_s_prompt_input_is_one_posting_text_and_passes_the_boundary()
    {
        Type input = PromptInputs(Product).Where(t => t == typeof(CriteriaSuggestionInput)).ShouldHaveSingleItem();
        Violations(input).ShouldBeEmpty();
        input.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.Name != "EqualityContract")
            .Select(p => (p.Name, p.PropertyType)).ShouldBe([("PostingText", typeof(PromptText))]);
    }

    /// <summary>Spec 0014: the converter's task is a fixed text of the task list, and the rule sees it there.</summary>
    [Fact]
    public void A9_the_converter_s_task_is_a_static_readonly_field_of_the_task_list()
    {
        System.Reflection.FieldInfo field = typeof(CriteriaSuggestionTasks).GetField(nameof(CriteriaSuggestionTasks.SuggestFromPosting))!;
        (field.IsStatic, field.IsInitOnly, typeof(CriteriaSuggestionTasks).Namespace).ShouldBe((true, true, ProductTasksNamespace));
        TaskViolations("AnewHr.Application", ProductTasksNamespace).ShouldBeEmpty();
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
        planted["InputWithRunTogetherNames"].ShouldBe(
            ["InputWithRunTogetherNames.Fullname: named like identity data", "InputWithRunTogetherNames.Phonenumber: named like identity data",
             "InputWithRunTogetherNames.Birthyear: named like identity data", "InputWithRunTogetherNames.Yob: named like identity data"],
            ignoreOrder: true);
        planted["InputWithProtectedCharacteristics"].ShouldBe(
            ["InputWithProtectedCharacteristics.NationalIdNumber: named like identity data", "InputWithProtectedCharacteristics.Religion: named like identity data",
             "InputWithProtectedCharacteristics.Married: named like identity data", "InputWithProtectedCharacteristics.MaritalStatus: named like identity data"],
            ignoreOrder: true);
        planted["InputWithCandidateImage"].ShouldBe(["InputWithCandidateImage.CandidateImage: named like identity data"]);
        planted["OpenInput"].ShouldBe(["OpenInput: a prompt input is sealed (a subtype could add any member)"]);
    }

    [Fact]
    public void A9_words_that_merely_contain_an_identity_word_are_not_reported()
    {
        Violations(typeof(Planted.PromptBoundary.PermittedInput)).ShouldBeEmpty(
            "Stage, Language, Usage, Coverage, Percentage, Average, Message, Trace, Grace hold a stem only inside an ordinary word");
    }

    /// <summary>
    /// Spec 0013, fix round 2 (review L-1): a national id, a postcode and the protected characteristics are identity data
    /// too. The choices on words that merely contain a new stem are pinned here: trace, grace and brace (embrace) are
    /// ordinary words; "international" is not (review round 3, Low-1), as InternationalId or IsInternational describe a
    /// nationality; disable(d) and health(y) are not taken out — a prompt input describes a candidate or a position,
    /// never a switch or a system's state, so such a member is renamed, not let through.
    /// </summary>
    [Theory]
    [InlineData("NationalIdNumber")]
    [InlineData("Nationality")]
    [InlineData("NationalId")]
    [InlineData("PassportNo")]
    [InlineData("Citizenship")]
    [InlineData("IdNumber")]
    [InlineData("Postcode")]
    [InlineData("PostalCode")]
    [InlineData("ZipCode")]
    [InlineData("Religion")]
    [InlineData("Religious")]
    [InlineData("Ethnicity")]
    [InlineData("Race")]
    [InlineData("MaritalStatus")]
    [InlineData("Married")]
    [InlineData("Marriage")]
    [InlineData("Pregnant")]
    [InlineData("Pregnancy")]
    [InlineData("Disability")]
    [InlineData("IsDisabled")]
    [InlineData("HealthCondition")]
    [InlineData("Healthy")]
    [InlineData("CandidateImage")]
    [InlineData("TraceRace")]
    [InlineData("IsInternational")]
    [InlineData("InternationalId")]
    public void A9_national_ids_and_protected_characteristics_are_named_like_identity_data(string member)
    {
        NamedLikeIdentity(member).ShouldBeTrue(member);
    }

    [Theory]
    [InlineData("Trace")]
    [InlineData("TraceLevel")]
    [InlineData("Grace")]
    [InlineData("Embrace")]
    [InlineData("Stage")]
    [InlineData("Posting")]
    [InlineData("Criteria")]
    public void A9_ordinary_words_holding_a_new_stem_are_not_named_like_identity_data(string member)
    {
        NamedLikeIdentity(member).ShouldBeFalse(member);
    }

    /// <summary>The namespace that holds every engine task of the product (spec 0013, fix round 1, review M-1).</summary>
    private const string ProductTasksNamespace = "AnewHr.Application.Common.Engine.Tasks";

    private const string PlantedTasksNamespace = "AnewHr.ArchitectureTests.Planted.EngineTasks";

    private static bool IsEngineTask(string typeFullName) =>
        typeFullName.StartsWith(typeof(EngineTask<,>).FullName!, StringComparison.Ordinal);

    /// <summary>
    /// Where the instructions of an engine task come from, as "Type.Member: why". An engine task's instructions are sent
    /// as the system message unchanged, so they must be fixed text of the product: a task is constructed only by the
    /// static initializer of a type in <paramref name="tasksNamespace"/>; such a type is a static class whose fields are
    /// all <c>static readonly</c>, and its initializer calls nothing but <see cref="EngineTask{TInput,TOutput}"/> and
    /// reads no other type's field — no concatenation, interpolation, formatting or lookup that could bring in a name.
    /// </summary>
    internal static IReadOnlyList<string> TaskViolations(string assembly, string tasksNamespace)
    {
        List<string> found = [];
        var types = Architecture.Types.Where(t => t.Assembly.FullName.StartsWith(assembly, StringComparison.Ordinal)).ToList();
        foreach (var type in types)
        {
            bool inTasks = type.Namespace.FullName == tasksNamespace;
            foreach (MethodCallDependency call in type.Dependencies.OfType<MethodCallDependency>()
                         .Where(d => IsEngineTask(d.TargetMember.DeclaringType.FullName) && d.TargetMember.Name.StartsWith(".ctor(", StringComparison.Ordinal)))
            {
                if (!inTasks || !call.OriginMember.Name.StartsWith(".cctor(", StringComparison.Ordinal))
                {
                    found.Add($"{type.Name}.{call.OriginMember.Name.Split('(')[0]}: builds an engine task outside the fixed task list ({tasksNamespace})");
                }
            }

            if (!inTasks)
            {
                continue;
            }

            foreach (string called in type.Dependencies.OfType<MethodCallDependency>()
                         .Where(d => !IsEngineTask(d.TargetMember.DeclaringType.FullName))
                         .Where(d => !(d.TargetMember.DeclaringType.FullName == typeof(object).FullName && d.TargetMember.Name.StartsWith(".ctor(", StringComparison.Ordinal)))
                         .Select(d => $"{d.TargetMember.DeclaringType.Name}.{d.TargetMember.Name.Split('(')[0]}")
                         .Distinct())
            {
                found.Add($"{type.Name}: calls {called} (instructions are fixed text)");
            }

            foreach (string read in type.Dependencies.OfType<AccessFieldDependency>()
                         .Where(d => d.TargetMember.DeclaringType.FullName != type.FullName)
                         .Select(d => $"{d.TargetMember.DeclaringType.Name}.{d.TargetMember.Name}")
                         .Distinct())
            {
                found.Add($"{type.Name}: reads {read} (instructions are fixed text)");
            }
        }

        foreach (Type type in Product.Concat([typeof(PromptBoundaryTests).Assembly])
                     .Where(a => a.FullName!.StartsWith(assembly, StringComparison.Ordinal))
                     .SelectMany(a => a.GetTypes())
                     .Where(t => t.Namespace == tasksNamespace && !t.IsNested))
        {
            if (!(type.IsAbstract && type.IsSealed))
            {
                found.Add($"{type.Name}: a task list is a static class");
            }

            found.AddRange(type.GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => !(f.IsStatic && f.IsInitOnly))
                .Select(f => $"{type.Name}.{f.Name}: a task is a static readonly field"));
        }

        return found;
    }

    [Fact]
    public void A9_an_engine_task_cannot_be_built_from_outside_the_engine()
    {
        typeof(EngineTask<,>).GetConstructors(BindingFlags.Instance | BindingFlags.Public).ShouldBeEmpty(
            "instructions are fixed product text: a public constructor would let any code send any text as the system message");
    }

    [Fact]
    public void A9_every_engine_task_of_the_product_is_a_fixed_text_of_the_task_list()
    {
        new[] { "AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI" }
            .SelectMany(a => TaskViolations(a, ProductTasksNamespace)).ShouldBeEmpty();
    }

    [Fact]
    public void A9_self_test_each_planted_engine_task_violation_is_reported()
    {
        IReadOnlyList<string> found = TaskViolations("AnewHr.ArchitectureTests", PlantedTasksNamespace);

        found.ShouldContain($"HandlerBuildingATaskFromText.Build: builds an engine task outside the fixed task list ({PlantedTasksNamespace})");
        found.ShouldContain(v => v.StartsWith("ConcatenatingTasks: calls ", StringComparison.Ordinal) && v.Contains("MachineName", StringComparison.Ordinal));
        found.ShouldContain(v => v.StartsWith("ConcatenatingTasks: calls String.Concat", StringComparison.Ordinal));
        found.ShouldContain("WritableTasks.Rank: a task is a static readonly field");
        found.ShouldNotContain(v => v.StartsWith("PermittedTasks", StringComparison.Ordinal));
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
