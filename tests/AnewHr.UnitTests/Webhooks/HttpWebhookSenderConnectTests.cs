using System.Net;
using System.Net.Sockets;
using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Integrations;
using AnewHr.Infrastructure.Webhooks;
using NSubstitute;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>
/// Spec 0024, AC-2: the sender's connect path — the host is resolved and judged at the attempt, and the connection goes
/// to an address that was checked, never to the name.
/// </summary>
public sealed class HttpWebhookSenderConnectTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (HttpWebhookSender Sender, IWebhookConnector Connector) Sender(params string[] resolved)
    {
        IHostResolver resolver = Substitute.For<IHostResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([.. resolved.Select(IPAddress.Parse)]);
        IWebhookConnector connector = Substitute.For<IWebhookConnector>();
        connector.ConnectAsync(Arg.Any<IPEndPoint>(), Arg.Any<CancellationToken>()).Returns<ValueTask<Stream>>(_ => throw new SocketException((int)SocketError.ConnectionRefused));
        return (new HttpWebhookSender(new WebhookDestinations(resolver, WebhookDevelopmentReceiver.None), connector), connector);
    }

    private static WebhookRequest Request(string address = "https://hooks.example.test:8443/in?token=x")
    {
        WebhookAddress.TryParse(address, out WebhookAddress? parsed, out _).ShouldBeTrue();
        return new WebhookRequest(parsed!, Guid.CreateVersion7(), 1_765_000_000, "v1=00", "{}"u8.ToArray());
    }

    [Theory]
    [InlineData("10.0.0.7")]
    [InlineData("169.254.169.254")]
    [InlineData("::ffff:192.168.1.1")]
    public async Task AC2_a_name_resolving_to_a_refused_address_at_the_attempt_is_never_connected(string refused)
    {
        (HttpWebhookSender sender, IWebhookConnector connector) = Sender("93.184.215.14", refused);
        using (sender)
        {
            WebhookSendResult result = await sender.SendAsync(Request(), Ct);

            result.Outcome.ShouldBe(WebhookOutcome.AddressNotAllowed);
            result.StatusCode.ShouldBeNull();
            await connector.DidNotReceiveWithAnyArgs().ConnectAsync(default!, Ct);
        }
    }

    [Fact]
    public async Task AC2_a_host_that_no_longer_resolves_is_never_connected()
    {
        (HttpWebhookSender sender, IWebhookConnector connector) = Sender();
        using (sender)
        {
            (await sender.SendAsync(Request(), Ct)).Outcome.ShouldBe(WebhookOutcome.AddressNotAllowed);
            await connector.DidNotReceiveWithAnyArgs().ConnectAsync(default!, Ct);
        }
    }

    [Fact]
    public async Task AC2_the_connection_goes_to_each_checked_address_and_port_and_a_refused_connection_fails_the_attempt()
    {
        (HttpWebhookSender sender, IWebhookConnector connector) = Sender("93.184.215.14", "2606:4700:4700::1111");
        using (sender)
        {
            WebhookSendResult result = await sender.SendAsync(Request(), Ct);

            result.Outcome.ShouldBe(WebhookOutcome.ConnectionFailed);
            await connector.Received(1).ConnectAsync(new IPEndPoint(IPAddress.Parse("93.184.215.14"), 8443), Arg.Any<CancellationToken>());
            await connector.Received(1).ConnectAsync(new IPEndPoint(IPAddress.Parse("2606:4700:4700::1111"), 8443), Arg.Any<CancellationToken>());
        }
    }

    /// <summary>
    /// Review round 1, L-3 / VERIFY round 1, F-1: the handler's values. With a proxy the connect callback would judge
    /// the proxy's address and the proxy would resolve and reach the receiver itself, after every check.
    /// </summary>
    [Fact]
    public void AC2_the_handler_uses_no_proxy_follows_no_redirect_and_never_drains_an_answer()
    {
        IHostResolver resolver = Substitute.For<IHostResolver>();
        using System.Net.Http.SocketsHttpHandler handler = HttpWebhookSender.CreateHandler(
            new WebhookDestinations(resolver, WebhookDevelopmentReceiver.None), Substitute.For<IWebhookConnector>(), trust: null);

        handler.UseProxy.ShouldBeFalse("no proxy: the connection goes to the checked address");
        handler.Proxy.ShouldBeNull();
        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.MaxResponseDrainSize.ShouldBe(0);
        handler.MaxResponseHeadersLength.ShouldBe(16, "answer headers capped at 16 KB (review round 2, Info-3)");
        handler.ConnectTimeout.ShouldBe(IWebhookSender.ConnectTimeout);
        handler.UseCookies.ShouldBeFalse();
        handler.ConnectCallback.ShouldNotBeNull();
        handler.SslOptions.RemoteCertificateValidationCallback.ShouldBeNull("the system's roots judge the certificate");
    }

    [Fact]
    public async Task AC2_an_ip_literal_in_a_refused_range_is_never_connected()
    {
        (HttpWebhookSender sender, IWebhookConnector connector) = Sender("93.184.215.14");
        using (sender)
        {
            (await sender.SendAsync(Request("https://127.0.0.1:8443/in"), Ct)).Outcome.ShouldBe(WebhookOutcome.AddressNotAllowed);
            await connector.DidNotReceiveWithAnyArgs().ConnectAsync(default!, Ct);
        }
    }
}
