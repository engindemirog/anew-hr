using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Integrations;
using AnewHr.Infrastructure.Webhooks;
using ArchUnitNET.Domain.Dependencies;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;
using IType = ArchUnitNET.Domain.IType;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0024, AC-2, AC-8 and AC-9 (S4, S5): webhook management is for Administrators only; the product calls a receiver
/// through one sender alone, which owns its handler — no client factory (so no logging handler), no certificate
/// validation callback anywhere in the product, proxy and redirects switched off, connecting through its own callback;
/// only the dispatcher sends; every webhook request, answer and view declares its own <c>ToString</c>. Each scan is shown
/// to catch a planted violation.
/// </summary>
public sealed class WebhookRulesTests
{
    private const string Feature = "AnewHr.Application.Features.Webhooks";
    private const string Planted = "AnewHr.ArchitectureTests.Planted.Webhooks";

    private static readonly string[] HttpTypes =
    [
        "System.Net.Http.HttpClient", "System.Net.Http.HttpMessageInvoker", "System.Net.Http.SocketsHttpHandler",
        "System.Net.Http.HttpClientHandler", "System.Net.Http.IHttpClientFactory", "System.Net.Http.DelegatingHandler",
    ];

    private static readonly string[] ValidationCallbacks =
    [
        "set_ServerCertificateCustomValidationCallback", "set_RemoteCertificateValidationCallback", "get_DangerousAcceptAnyServerCertificateValidator",
    ];

    private static IEnumerable<IType> TypesUnder(string prefix) =>
        Architecture.Types.Where(t => t.FullName.StartsWith(prefix, StringComparison.Ordinal));

    private static string Outer(IType t) => t.FullName.Split('+')[0];

    /// <summary>Types under <paramref name="prefix"/> that use an HTTP client, handler or factory type.</summary>
    internal static string[] HttpUsers(string prefix) =>
        [.. TypesUnder(prefix).Where(t => t.Dependencies.Any(d => HttpTypes.Contains(d.Target.FullName))).Select(Outer).Distinct().Order()];

    /// <summary>Types under <paramref name="prefix"/> that use a client factory or a delegating (logging) handler.</summary>
    internal static string[] FactoryUsers(string prefix) =>
        [.. TypesUnder(prefix).Where(t => t.Dependencies.Any(d => d.Target.FullName is "System.Net.Http.IHttpClientFactory" or "System.Net.Http.DelegatingHandler"
            || d.Target.FullName.StartsWith("Microsoft.Extensions.Http", StringComparison.Ordinal))).Select(Outer).Distinct().Order()];

    /// <summary>Types under <paramref name="prefix"/> that set or take a certificate validation callback.</summary>
    internal static string[] ValidationCallbackUsers(string prefix) =>
        [.. TypesUnder(prefix).Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d => ValidationCallbacks.Contains(d.TargetMember.Name.Split('(')[0])))
            .Select(Outer).Distinct().Order()];

    private static string[] Calls(IType type) =>
        [.. type.Dependencies.OfType<MethodCallDependency>().Select(d => d.TargetMember.Name.Split('(')[0]).Distinct()];

    private static IType Sender => Architecture.Types.Single(t => t.FullName == typeof(HttpWebhookSender).FullName);

    [Fact]
    public void AC9_only_the_webhook_sender_uses_an_http_client_type_in_the_webhook_code_and_none_uses_a_factory()
    {
        HttpUsers("AnewHr.Infrastructure.Webhooks").ShouldBe([typeof(HttpWebhookSender).FullName!]);
        HttpUsers("AnewHr.Application").ShouldBeEmpty();
        HttpUsers("AnewHr.Persistence").ShouldBeEmpty();
        FactoryUsers("AnewHr.Infrastructure.Webhooks").ShouldBeEmpty();
        FactoryUsers("AnewHr.Application").ShouldBeEmpty();
        Sender.Dependencies.ShouldNotContain(d => d.Target.FullName.StartsWith("Microsoft.Extensions.Logging", StringComparison.Ordinal), "the sender logs nothing");
    }

    [Fact]
    public void AC2_no_product_code_validates_a_certificate_with_a_callback()
    {
        foreach (string product in new[] { "AnewHr.Domain", "AnewHr.Application", "AnewHr.Persistence", "AnewHr.Infrastructure", "AnewHr.WebAPI" })
        {
            ValidationCallbackUsers(product).ShouldBeEmpty(product);
        }
    }

    [Fact]
    public void AC2_the_sender_switches_off_proxy_and_redirects_and_connects_through_its_own_callback()
    {
        Calls(Sender).ShouldContain("set_UseProxy");
        Calls(Sender).ShouldContain("set_AllowAutoRedirect");
        Calls(Sender).ShouldContain("set_ConnectCallback");
        Calls(Sender).ShouldContain("set_MaxResponseDrainSize");
        Calls(Sender).ShouldNotContain("set_Proxy", "Proxy is set to null only through UseProxy = false; any other proxy would connect to the name");
    }

    [Fact]
    public void AC5_only_the_dispatcher_sends_a_webhook_and_only_the_sender_implements_sending()
    {
        Architecture.Types
            .Where(t => !t.FullName.StartsWith("AnewHr.ArchitectureTests", StringComparison.Ordinal))
            .Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d => d.TargetMember.DeclaringType.FullName == typeof(IWebhookSender).FullName && d.TargetMember.Name.StartsWith("SendAsync", StringComparison.Ordinal)))
            .Select(Outer).Distinct().ShouldBe([typeof(WebhookDispatcher).FullName!]);
        InfrastructureAssembly.GetTypes().Concat(ApplicationAssembly.GetTypes()).Concat(PersistenceAssembly.GetTypes())
            .Where(t => t is { IsClass: true } && typeof(IWebhookSender).IsAssignableFrom(t)).ShouldBe([typeof(HttpWebhookSender)]);
    }

    [Fact]
    public void Self_test_each_scan_catches_its_planted_violation()
    {
        HttpUsers(Planted).ShouldContain($"{Planted}.PlantedLoggedSender");
        FactoryUsers(Planted).ShouldBe([$"{Planted}.PlantedLoggedSender"]);
        ValidationCallbackUsers(Planted).ShouldBe([$"{Planted}.PlantedLoggedSender"]);
        CriteriaSuggestionRedactionTests.Violations([typeof(Planted.Webhooks.PlantedPrintingRequest)]).ShouldNotBeEmpty();
    }

    // Roles (AC-8) and printing (AC-9).

    private static IReadOnlyList<Type> Requests() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) == true && typeof(IBaseRequest).IsAssignableFrom(t))];

    [Fact]
    public void AC8_the_scan_sees_every_webhook_request_and_each_declares_exactly_the_administrator_role()
    {
        Requests().Select(t => t.Name).ShouldBe(
            ["RegisterWebhookEndpointCommand", "DisableWebhookEndpointCommand", "EnableWebhookEndpointCommand", "DeleteWebhookEndpointCommand", "ListWebhookEndpointsQuery", "ListWebhookDeliveriesQuery"],
            ignoreOrder: true);
        var declared = Requests().ToDictionary(t => t.Name, t => RuntimeHelpers.GetUninitializedObject(t) is ISecuredRequest secured ? secured.Roles : null);
        declared.Where(d => d.Value is not [Roles.Admin]).Select(d => d.Key).ShouldBeEmpty();
        Requests().ShouldAllBe(t => !typeof(IAnonymousRequest).IsAssignableFrom(t) && !typeof(IIntegrationRequest).IsAssignableFrom(t));
    }

    private static IEnumerable<Type> Carriers() =>
        ApplicationAssembly.GetTypes().Where(t => t.Namespace?.StartsWith(Feature, StringComparison.Ordinal) == true)
            .Concat(WebApiAssembly.GetTypes().Where(t => t.FullName!.StartsWith("AnewHr.WebAPI.Controllers.WebhooksController", StringComparison.Ordinal)))
            .Concat([typeof(WebhookRequest), typeof(ClaimedDelivery), typeof(WebhookEndpointRow), typeof(WebhookEndpointState)])
            .Where(t => t.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null);

    [Fact]
    public void AC9_every_webhook_request_answer_and_view_that_could_hold_an_address_a_code_or_a_secret_declares_its_own_ToString()
    {
        string[] printing = [.. CriteriaSuggestionRedactionTests.Violations(Carriers()).Select(n => n.Split('.').Last())];
        printing.ShouldBe(
            // Ids, enums, times and counts only: nothing of theirs is secret.
            ["DisableWebhookEndpointCommand", "DeleteWebhookEndpointCommand", "ListWebhookEndpointsQuery", "ListWebhookDeliveriesQuery", "WebhookEndpointChanged", "WebhookDeliveriesView"],
            ignoreOrder: true);
        typeof(WebhookEvent).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name)
            .ShouldBe(["PositionBusinessId", "CandidateBusinessId"], ignoreOrder: true, "the payload's only texts are business ids");
    }
}
