using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;
using AnewHr.Infrastructure.Webhooks;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-5: two workers never send a delivery twice; a worker that stopped mid-claim leaves a lease that expires,
/// after which the delivery is claimed and sent again (at least once); a stale worker's finish does not overwrite the
/// newer claim but its attempt is recorded. The hosted worker runs passes by itself when enabled.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookWorkerConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC5_two_dispatchers_running_at_once_send_each_delivery_exactly_once()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid first, _) = await bed.Api.RegisteredAsync("First");
        bed.Api.Resolver.Set("second.example.test", TestHostResolver.Public);
        (Guid second, _) = await bed.Api.RegisteredAsync("Second", "https://second.example.test/in");
        await bed.QueuedAsync(first, 20);
        await bed.QueuedAsync(second, 20);
        WebhookDispatcher other = ActivatorUtilities.CreateInstance<WebhookDispatcher>(bed.Install.Factory.Services);

        for (int round = 0; round < 3; round++)
        {
            await Task.WhenAll(bed.RunOnceAsync(), other.RunOnceAsync(Ct), bed.RunOnceAsync(), other.RunOnceAsync(Ct));
        }

        bed.Receiver.Received.Count.ShouldBe(40);
        bed.Receiver.Received.Select(r => r.Header("Anew-Webhook-Id")).Distinct().Count().ShouldBe(40);
        (await bed.Api.DeliveryRowsAsync()).ShouldAllBe(d => d.Status == WebhookDeliveryStatus.Delivered && d.Attempts == 1);
        (await bed.Api.AttemptRecordsAsync()).Count.ShouldBe(40);
    }

    [Fact]
    public async Task AC5_a_claim_left_by_a_stopped_worker_is_taken_over_after_its_lease_and_the_stale_finish_does_not_overwrite()
    {
        await using WebhookDeliveryBed bed = await WebhookDeliveryBed.CreateAsync(postgres.NewInstallation());
        (Guid endpoint, _) = await bed.Api.RegisteredAsync();
        Guid delivery = (await bed.QueuedAsync(endpoint)).Single();

        // A worker claims and stops before sending.
        ClaimedDelivery stale;
        using (IServiceScope scope = bed.Install.Factory.Services.CreateScope())
        {
            stale = (await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().ClaimAsync(bed.Install.Clock.GetUtcNow(), 8, 10, [], Ct)).ShouldHaveSingleItem();
        }

        await bed.RunOnceAsync();
        bed.Receiver.Received.ShouldBeEmpty("held by the stopped worker's lease");

        bed.Install.Clock.Advance(IWebhookDeliveryDirectory.Lease);
        await bed.RunOnceAsync();
        bed.Receiver.Received.Count.ShouldBe(1, "taken over after the lease");
        (await bed.Api.DeliveryRowsAsync()).Single().Status.ShouldBe(WebhookDeliveryStatus.Delivered);

        // The stopped worker comes back and finishes its old claim: not applied, but its attempt is recorded.
        using (IServiceScope scope = bed.Install.Factory.Services.CreateScope())
        {
            DateTimeOffset at = bed.Install.Clock.GetUtcNow();
            WebhookDeliveryStatus? applied = await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().FinishAsync(
                stale.Id,
                stale.LeaseToken,
                new DeliveryFinish(WebhookDeliveryStatus.Pending, at.AddMinutes(1), WebhookOutcome.HttpStatus, 500, at),
                new AnewHr.Domain.Audit.WebhookAttemptRecord(Guid.CreateVersion7(), stale.TenantId, stale.Id, stale.EndpointId, at, WebhookOutcome.HttpStatus, 500, 5),
                Ct);
            applied.ShouldBeNull("the claim was taken over");
            (await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().StillHeldAsync(stale.Id, stale.LeaseToken, at, Ct)).ShouldBeFalse();
        }

        WebhookDelivery row = (await bed.Api.DeliveryRowsAsync()).Single();
        (row.Id, row.Status, row.Attempts, row.LastOutcome).ShouldBe((delivery, WebhookDeliveryStatus.Delivered, 1, WebhookOutcome.Delivered));
        (await bed.Api.AttemptRecordsAsync()).Select(a => a.Outcome).ShouldBe([WebhookOutcome.Delivered, WebhookOutcome.HttpStatus], ignoreOrder: true);
    }

    [Fact]
    public async Task AC5_the_hosted_worker_delivers_by_itself_every_five_seconds_of_its_clock()
    {
        WebhookReceiver receiver = await WebhookReceiver.StartAsync();
        await using (receiver.ConfigureAwait(false))
        {
            var connector = new MappingWebhookConnector(() => receiver.Port);
            await using IntegrationInstall install = await IntegrationInstall.CreateAsync(
                postgres.NewInstallation(),
                replaceServices: services =>
                {
                    MappingWebhookConnector.Install(connector)(services);
                    services.AddHostedService<WebhookWorker>();
                });
            var api = new WebhookApi(install);
            (Guid endpoint, _) = await api.RegisteredAsync();
            var queued = WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), install.AcmeId, install.Clock.GetUtcNow(), "POZ-2026-001", "A-0001", AnewHr.Domain.Recruiting.ApplicationStage.Screening);
            await install.SeedAsync(queued);
            await install.SeedAsync(new WebhookDelivery(Guid.CreateVersion7(), install.AcmeId, queued.Id, endpoint, install.Clock.GetUtcNow()));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (receiver.Received.IsEmpty && watch.Elapsed < TimeSpan.FromSeconds(15))
            {
                install.Clock.Advance(WebhookWorker.Interval);
                await Task.Delay(100, Ct);
            }

            receiver.Received.ShouldHaveSingleItem();
        }
    }
}
