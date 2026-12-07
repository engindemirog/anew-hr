using System.Net;
using AnewHr.Domain.Integrations;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-2 at send time: a name that resolved to a public address at registration and now resolves (in part) to
/// a refused one is never connected — the host is resolved again and every address judged at each attempt, and the
/// connection goes to an address that passed (DNS rebinding).
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookAddressRebindingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    [InlineData("::ffff:192.168.1.1")]
    [InlineData("fd00::1")]
    public async Task AC2_a_name_rebound_to_a_refused_address_after_registration_is_never_connected(string refused)
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);
        bed.Connector.Map(IPAddress.Parse(refused)); // were it connected, the receiver would answer: it must not be.

        bed.Api.Resolver.Set(TestHostResolver.Hooks, IPAddress.Parse(refused));
        await bed.RunOnceAsync();
        bed.Api.Resolver.Set(TestHostResolver.Hooks, TestHostResolver.Public, IPAddress.Parse(refused));
        bed.Install.Clock.Advance(TimeSpan.FromMinutes(1));
        await bed.RunOnceAsync();

        bed.Connector.Asked.ShouldBeEmpty();
        bed.Receiver.Received.ShouldBeEmpty();
        (await bed.Api.AttemptRecordsAsync()).Select(a => a.Outcome).ShouldBe([WebhookOutcome.AddressNotAllowed, WebhookOutcome.AddressNotAllowed]);
        WebhookDelivery delivery = (await bed.Api.DeliveryRowsAsync()).Single();
        (delivery.Status, delivery.Attempts).ShouldBe((WebhookDeliveryStatus.Pending, 2), "refused attempts follow the schedule like any failure");

        // Rebound back to a public address, the next attempt goes there.
        bed.Api.Resolver.Set(TestHostResolver.Hooks, TestHostResolver.Public);
        bed.Install.Clock.Advance(TimeSpan.FromMinutes(5));
        await bed.RunOnceAsync();
        bed.Connector.Asked.ShouldHaveSingleItem().Address.ShouldBe(TestHostResolver.Public);
        (await bed.Api.DeliveryRowsAsync()).Single().Status.ShouldBe(WebhookDeliveryStatus.Delivered);
    }

    [Fact]
    public async Task AC2_a_name_that_no_longer_resolves_is_never_connected()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);

        bed.Api.Resolver.Set(TestHostResolver.Hooks);
        await bed.RunOnceAsync();

        bed.Connector.Asked.ShouldBeEmpty();
        (await bed.Api.AttemptRecordsAsync()).Single().Outcome.ShouldBe(WebhookOutcome.AddressNotAllowed);
    }

    [Fact]
    public async Task AC2_of_several_public_addresses_only_checked_ones_are_connected_in_turn()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        IPAddress unmapped = IPAddress.Parse("93.184.215.20");
        bed.Api.Resolver.Set(TestHostResolver.Hooks, unmapped, TestHostResolver.Public);
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        await bed.QueuedAsync(endpoint);

        await bed.RunOnceAsync();

        bed.Connector.Asked.Select(e => e.Address).ShouldBe([unmapped, TestHostResolver.Public]);
        bed.Receiver.Received.ShouldHaveSingleItem();
    }
}
