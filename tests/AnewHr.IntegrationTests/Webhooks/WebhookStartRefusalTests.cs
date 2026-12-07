using AnewHr.Infrastructure.Webhooks;
using AnewHr.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-2 (Clarify, The address): the loopback receiver setting admits <c>https://localhost:{port}</c> for a
/// developer's machine only — set anywhere but Development, the host refuses to start with one Critical line naming the
/// setting and nothing else.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookStartRefusalTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC2_the_loopback_receiver_setting_outside_development_refuses_the_start()
    {
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true, logs: logs);
        await using var configured = factory.WithWebHostBuilder(b => b.UseSetting(WebhookSettings.LoopbackReceiverPortKey, "8443"));

        Should.Throw<Exception>(() => configured.CreateClient(), "the refused product must not serve");

        string refusal = logs.Lines.Where(l => l.Contains("Critical", StringComparison.Ordinal)).ShouldHaveSingleItem();
        refusal.ShouldContain(WebhookSettings.LoopbackReceiverPortKey);
        refusal.ShouldNotContain("localhost");
    }

    [Fact]
    public async Task AC2_the_loopback_receiver_setting_in_development_starts_and_admits_only_that_port()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        await using var configured = factory.WithWebHostBuilder(b => b.UseEnvironment("Development").UseSetting(WebhookSettings.LoopbackReceiverPortKey, "8443"));

        using HttpClient client = configured.CreateClient();
        WebhookSettings settings = (WebhookSettings)configured.Services.GetService(typeof(WebhookSettings))!;
        settings.LoopbackReceiverPort.ShouldBe(8443);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("port")]
    public void AC2_a_loopback_receiver_setting_that_is_not_a_port_is_refused(string value) =>
        Should.Throw<InvalidOperationException>(() => WebhookSettings.From(
            new ConfigurationBuilder().AddInMemoryCollection([new(WebhookSettings.LoopbackReceiverPortKey, value)]).Build()));
}
