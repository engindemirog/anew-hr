using System.Net;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.Infrastructure.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0024: an <see cref="IntegrationInstall"/> whose webhook sender reaches the stub <see cref="WebhookReceiver"/>
/// through the <see cref="MappingWebhookConnector"/>, trusting the test root; the worker is off and the test drives the
/// dispatcher pass by pass.
/// </summary>
public sealed class WebhookDeliveryBed : IAsyncDisposable
{
    private WebhookDeliveryBed(IntegrationInstall install, WebhookReceiver receiver, MappingWebhookConnector connector)
    {
        Install = install;
        Receiver = receiver;
        Connector = connector;
        Api = new WebhookApi(install);
    }

    public IntegrationInstall Install { get; }

    public WebhookReceiver Receiver { get; }

    public MappingWebhookConnector Connector { get; }

    public WebhookApi Api { get; }

    public WebhookDispatcher Dispatcher => Install.Factory.Services.GetRequiredService<WebhookDispatcher>();

    public static async Task<WebhookDeliveryBed> CreateAsync(string connectionString, Microsoft.Extensions.Logging.ILoggerProvider? logs = null)
    {
        WebhookReceiver receiver = await WebhookReceiver.StartAsync();
        var connector = new MappingWebhookConnector(() => receiver.Port);
        IntegrationInstall install = await IntegrationInstall.CreateAsync(connectionString, logs, MappingWebhookConnector.Install(connector));
        return new WebhookDeliveryBed(install, receiver, connector);
    }

    public Task RunOnceAsync() => Dispatcher.RunOnceAsync(TestContext.Current.CancellationToken);

    /// <summary>An Open position and a candidate of Acme, seeded; answers both.</summary>
    public async Task<(Position Position, Candidate Candidate)> PositionAndCandidateAsync(string fullName = "Ayşe Yılmaz", string email = "ayse@example.test")
    {
        Position position = Install.NewPosition(PositionStatus.Open);
        Candidate candidate = Install.NewCandidate(fullName: fullName, email: email, phone: "+90 555 000 0000");
        await Install.SeedAsync(position, candidate);
        return (position, candidate);
    }

    /// <summary>Sena adds the candidate to the position through the API — the action that queues application.created.</summary>
    public async Task AddApplicationAsync(Candidate candidate, Position position)
    {
        ApiResult added = await Install.Auth.SendAsync(HttpMethod.Post, $"{CandidateApi.Url}/{candidate.Id}/applications", new { positionId = position.Id }, await Install.TokenAsync("sena@acme.test"));
        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
    }

    /// <summary><paramref name="count"/> queued events of Acme, each with one pending delivery to <paramref name="endpointId"/>, seeded.</summary>
    public async Task<Guid[]> QueuedAsync(Guid endpointId, int count = 1)
    {
        DateTimeOffset now = Install.Clock.GetUtcNow();
        var events = Enumerable.Range(1, count)
            .Select(i => WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), Install.AcmeId, now, "POZ-2026-001", $"A-{i:D4}", ApplicationStage.Screening))
            .ToArray();
        WebhookDelivery[] deliveries = [.. events.Select(e => new WebhookDelivery(Guid.CreateVersion7(), Install.AcmeId, e.Id, endpointId, now))];
        await Install.SeedAsync(events);
        await Install.SeedAsync(deliveries);
        return [.. deliveries.Select(d => d.Id)];
    }

    public async ValueTask DisposeAsync()
    {
        await Install.DisposeAsync();
        await Receiver.DisposeAsync();
    }
}
