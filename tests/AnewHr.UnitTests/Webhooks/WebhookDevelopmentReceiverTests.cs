using System.Net;
using AnewHr.Application.Common.Integrations;
using NSubstitute;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>
/// Spec 0024, AC-2 (Clarify, Development receiver): the one exception is <c>https://localhost:&lt;port&gt;</c> on the
/// configured port, reaching loopback only; nothing else is relaxed. (The start refusal outside Development is proven
/// by the integration test of the host.)
/// </summary>
public sealed class WebhookDevelopmentReceiverTests
{
    private static WebhookDestinations Destinations(int? port, params string[] resolved)
    {
        IHostResolver resolver = Substitute.For<IHostResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([.. resolved.Select(IPAddress.Parse)]);
        return new WebhookDestinations(resolver, new WebhookDevelopmentReceiver(port));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC2_localhost_on_the_configured_port_reaches_loopback() =>
        (await Destinations(9443, "127.0.0.1", "::1").CheckAsync("localhost", 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.Allowed);

    [Fact]
    public async Task AC2_localhost_on_another_port_is_refused() =>
        (await Destinations(9443, "127.0.0.1").CheckAsync("localhost", 9444, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);

    [Fact]
    public async Task AC2_localhost_resolving_outside_loopback_is_refused_even_on_the_port() =>
        (await Destinations(9443, "10.0.0.1").CheckAsync("localhost", 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("10.0.0.1")]
    public async Task AC2_a_loopback_or_private_literal_stays_refused_on_the_port(string literal) =>
        (await Destinations(9443).CheckAsync(literal, 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);

    [Fact]
    public async Task AC2_another_name_resolving_to_loopback_stays_refused_on_the_port() =>
        (await Destinations(9443, "127.0.0.1").CheckAsync("hooks.example.test", 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);

    [Theory]
    [InlineData("localhost.")]
    [InlineData("LOCALHOST")]
    public async Task AC2_the_name_localhost_with_a_trailing_dot_or_in_capitals_is_the_receiver_too(string host) =>
        (await Destinations(9443, "127.0.0.1").CheckAsync(host, 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.Allowed);

    /// <summary>VERIFY round 1, F-4: the exception is the name <c>localhost</c> exactly, not every name under it.</summary>
    [Theory]
    [InlineData("alias.localhost")]
    [InlineData("alias.localhost.")]
    [InlineData("a.b.localhost")]
    [InlineData("localhost..")]
    public async Task F4_a_name_under_localhost_is_refused_even_on_the_receiver_port(string host) =>
        (await Destinations(9443, "127.0.0.1").CheckAsync(host, 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);

    [Fact]
    public async Task AC2_without_the_setting_localhost_is_refused() =>
        (await Destinations(null, "127.0.0.1").CheckAsync("localhost", 9443, Ct)).Verdict.ShouldBe(DestinationVerdict.NotAllowed);
}
