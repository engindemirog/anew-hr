using System.Net;
using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024, AC-3 through the API: adding an application by hand, a CSV import, a forward move, a step back and a bulk
/// move each queue one event per application for each <i>Active</i> endpoint of the organization subscribed to its type —
/// in the action's transaction — and nothing for the others; archive, restore and refused actions queue nothing.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookEventQueueTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Acme's endpoints of every kind of AC-3, and one of Globex, stored straight in the database.</summary>
    private sealed record Endpoints(Guid Both, Guid CreatedOnly, Guid StageOnly, Guid Disabled, Guid Deleted, Guid Globex)
    {
        public Guid[] All => [Both, CreatedOnly, StageOnly, Disabled, Deleted, Globex];
    }

    private static async Task<Endpoints> SeedEndpointsAsync(PositionInstall install)
    {
        User ada = await TestTenants.QueryAsync(install.Factory, c => c.Users.IgnoreQueryFilters().SingleAsync(u => u.Email == "ada@acme.test", Ct));
        User gul = await TestTenants.AddUserAsync(install.Factory, install.Globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        DateTimeOffset now = install.Clock.GetUtcNow();
        WebhookEndpoint Endpoint(User creator, string name, bool created, bool stage) =>
            new(Guid.CreateVersion7(), creator.TenantId, name, $"https://{name.ToLowerInvariant()}.example.test/in?token=t", created, stage, "w1.c2VhbGVk", creator.Id, now);
        WebhookEndpoint both = Endpoint(ada, "Both", true, true);
        WebhookEndpoint created = Endpoint(ada, "Created", true, false);
        WebhookEndpoint stage = Endpoint(ada, "Stage", false, true);
        WebhookEndpoint disabled = Endpoint(ada, "Disabled", true, true);
        WebhookEndpoint deleted = Endpoint(ada, "Deleted", true, true);
        WebhookEndpoint globex = Endpoint(gul, "Globex", true, true);
        await TestTenants.QueryAsync(install.Factory, async c =>
        {
            c.AddRange(both, created, stage, disabled, deleted, globex);
            return await c.SaveChangesAsync(Ct);
        });
        await TestIdentities.ExecuteAsync(
            TestIdentities.OwnerOf(install.Factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()[$"ConnectionStrings:{AnewHr.Persistence.PersistenceServiceRegistration.ConnectionStringName}"]!),
            $"""
            UPDATE webhook_endpoints SET status = 'Disabled', status_changed_at = now(), status_changed_by_user_id = created_by_user_id WHERE id = '{disabled.Id}';
            UPDATE webhook_endpoints SET status = 'Deleted', sealed_secret = NULL, status_changed_at = now(), status_changed_by_user_id = created_by_user_id WHERE id = '{deleted.Id}';
            """);
        return new Endpoints(both.Id, created.Id, stage.Id, disabled.Id, deleted.Id, globex.Id);
    }

    private sealed record Queued(WebhookEventType Type, string Candidate, ApplicationStage? Stage, ApplicationStage? From, ApplicationStage? To, Guid Endpoint, WebhookDeliveryStatus Status, int Attempts);

    private static Task<List<Queued>> QueuedAsync(PositionInstall install) =>
        TestTenants.QueryAsync(install.Factory, async c =>
            (await (from d in c.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking()
                    join e in c.WebhookEvents.IgnoreQueryFilters().AsNoTracking() on d.EventId equals e.Id
                    orderby e.Id, d.EndpointId
                    select new Queued(e.Type, e.CandidateBusinessId, e.Stage, e.FromStage, e.ToStage, d.EndpointId, d.Status, d.Attempts)).ToListAsync(Ct)));

    private static Task<int> EventCountAsync(PositionInstall install) =>
        TestTenants.QueryAsync(install.Factory, c => c.WebhookEvents.IgnoreQueryFilters().CountAsync(Ct));

    private static async Task<string> BusinessIdOfAsync(PositionInstall install, Guid applicationId) =>
        await TestTenants.QueryAsync(install.Factory, c =>
            (from a in c.Applications.IgnoreQueryFilters() join cand in c.Candidates.IgnoreQueryFilters() on a.CandidateId equals cand.Id where a.Id == applicationId select cand.BusinessId).SingleAsync(Ct));

    [Fact]
    public async Task AC3_each_action_queues_one_event_per_application_for_each_active_subscribed_endpoint_and_none_for_the_others()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        string positionBusinessId = (await install.StoredAsync(position)).BusinessId;
        Endpoints endpoints = await SeedEndpointsAsync(install);

        // Added by hand: application.created to Both and Created.
        Guid first = await pipeline.ApplicationAsync(sena, position);
        string firstId = await BusinessIdOfAsync(install, first);
        List<Queued> queued = await QueuedAsync(install);
        queued.ShouldBe(
        [
            new(WebhookEventType.ApplicationCreated, firstId, ApplicationStage.Screening, null, null, endpoints.Both, WebhookDeliveryStatus.Pending, 0),
            new(WebhookEventType.ApplicationCreated, firstId, ApplicationStage.Screening, null, null, endpoints.CreatedOnly, WebhookDeliveryStatus.Pending, 0),
        ], ignoreOrder: true);
        (await TestTenants.QueryAsync(install.Factory, c => c.WebhookEvents.IgnoreQueryFilters().SingleAsync(Ct))).PositionBusinessId.ShouldBe(positionBusinessId);

        // A CSV import of 3 rows: one event per application created.
        ApiResult imported = await import.ImportAsync(sena, position, import.File(3));
        imported.Status.ShouldBe(HttpStatusCode.Created, imported.Body);
        queued = await QueuedAsync(install);
        queued.Count(q => q.Type == WebhookEventType.ApplicationCreated).ShouldBe(8);
        queued.Select(q => q.Endpoint).Distinct().ShouldBe([endpoints.Both, endpoints.CreatedOnly], ignoreOrder: true);
        (await EventCountAsync(install)).ShouldBe(4);

        // A forward move and a step back: application.stage_changed to Both and Stage.
        await pipeline.MovedAsync(sena, first, ApplicationStage.Interview);
        await pipeline.MovedAsync(sena, first, ApplicationStage.Screening);
        queued = await QueuedAsync(install);
        List<Queued> moves = [.. queued.Where(q => q.Type == WebhookEventType.ApplicationStageChanged)];
        moves.Select(q => (q.Candidate, q.From, q.To, q.Endpoint, q.Stage)).ShouldBe(
        [
            (firstId, ApplicationStage.Screening, ApplicationStage.Interview, endpoints.Both, null),
            (firstId, ApplicationStage.Screening, ApplicationStage.Interview, endpoints.StageOnly, null),
            (firstId, ApplicationStage.Interview, ApplicationStage.Screening, endpoints.Both, null),
            (firstId, ApplicationStage.Interview, ApplicationStage.Screening, endpoints.StageOnly, null),
        ], ignoreOrder: true);
        (await EventCountAsync(install)).ShouldBe(6);

        // A bulk move of 2: one event per application moved.
        Guid second = await pipeline.ApplicationAsync(sena, position, "Ali Veli", "ali@example.test");
        (await EventCountAsync(install)).ShouldBe(7);
        ApiResult bulk = await pipeline.MoveSeveralAsync(
            sena, position, "Screening", [(first, await pipeline.VersionAsync(sena, first)), (second, await pipeline.VersionAsync(sena, second))], MoveReasons.For(ApplicationStage.Interview)[0].ToString());
        bulk.Status.ShouldBe(HttpStatusCode.OK, bulk.Body);
        (await EventCountAsync(install)).ShouldBe(9);
        queued = await QueuedAsync(install);
        queued.Where(q => q.Type == WebhookEventType.ApplicationStageChanged && q.To == ApplicationStage.Interview && q.From == ApplicationStage.Screening)
            .Select(q => q.Candidate).Distinct().Count().ShouldBe(2);

        // Archive, restore, a refused move and a refused import queue nothing.
        await pipeline.ArchivedAsync(sena, second);
        (await pipeline.RestoreAsync(sena, second, await pipeline.VersionAsync(sena, second))).Status.ShouldBe(HttpStatusCode.OK);
        (await pipeline.MoveAsync(sena, first, "Outcome", await pipeline.VersionAsync(sena, first))).Status.ShouldBe(HttpStatusCode.Conflict, "skips a stage");
        (await pipeline.MoveAsync(sena, first, "Offer", 1)).Status.ShouldBe(HttpStatusCode.Conflict, "changed meanwhile");
        (await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("Bad row", "not-an-email")))).Status.ShouldBe(HttpStatusCode.Conflict);
        (await EventCountAsync(install)).ShouldBe(9);

        // Never one for the disabled, the deleted or another organization's endpoint; every delivery waits untouched.
        queued = await QueuedAsync(install);
        queued.ShouldNotContain(q => q.Endpoint == endpoints.Disabled || q.Endpoint == endpoints.Deleted || q.Endpoint == endpoints.Globex);
        queued.ShouldAllBe(q => q.Status == WebhookDeliveryStatus.Pending && q.Attempts == 0);
        queued.Count.ShouldBe((5 * 2) + (4 * 2));
    }

    [Fact]
    public async Task AC3_an_organization_with_no_subscribed_active_endpoint_queues_no_event()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);

        Guid application = await pipeline.ApplicationAsync(sena, position);
        await pipeline.MovedAsync(sena, application, ApplicationStage.Interview);

        (await EventCountAsync(install)).ShouldBe(0);
    }

    /// <summary>A failure after queuing: the outbox queues, then the action fails before its save.</summary>
    private sealed class FailingAfterQueue(IWebhookOutbox inner) : IWebhookOutbox
    {
        public async Task QueueAsync(WebhookEventDraft draft, CancellationToken cancellationToken)
        {
            await inner.QueueAsync(draft, cancellationToken);
            throw new InvalidOperationException("Planted failure after queuing.");
        }

        public async Task QueueManyAsync(IReadOnlyList<WebhookEventDraft> drafts, CancellationToken cancellationToken)
        {
            await inner.QueueManyAsync(drafts, cancellationToken);
            throw new InvalidOperationException("Planted failure after queuing.");
        }
    }

    [Fact]
    public async Task AC3_a_failure_after_queuing_leaves_neither_the_action_nor_the_event()
    {
        bool fail = false;
        await using PositionInstall install = await PositionInstall.CreateAsync(
            postgres.NewInstallation(),
            replaceServices: services =>
            {
                ServiceDescriptor real = services.Single(s => s.ServiceType == typeof(IWebhookOutbox));
                services.Remove(real);
                services.AddScoped(sp =>
                {
                    var outbox = (IWebhookOutbox)ActivatorUtilities.CreateInstance(sp, real.ImplementationType!);
                    return fail ? new FailingAfterQueue(outbox) : outbox;
                });
            });
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        await SeedEndpointsAsync(install);
        Guid application = await pipeline.ApplicationAsync(sena, position);
        (await EventCountAsync(install)).ShouldBe(1);
        int applicationsBefore = await TestTenants.QueryAsync(install.Factory, c => c.Applications.IgnoreQueryFilters().CountAsync(Ct));

        fail = true;
        (await pipeline.MoveAsync(sena, application, "Interview", await pipeline.VersionAsync(sena, application))).Status.ShouldBe(HttpStatusCode.InternalServerError);
        Guid candidate = await pipeline.Candidates.RecordedAsync(sena, "Zeynep Kaya", "zeynep@example.test");
        (await pipeline.Candidates.AddApplicationAsync(sena, candidate, position)).Status.ShouldBe(HttpStatusCode.InternalServerError);

        (await pipeline.StateAsync(application)).Stage.ShouldBe(ApplicationStage.Screening, "the move was rolled back with its event");
        (await TestTenants.QueryAsync(install.Factory, c => c.Applications.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(applicationsBefore, "the add was rolled back with its event");
        (await EventCountAsync(install)).ShouldBe(1);
        (await TestTenants.QueryAsync(install.Factory, c => c.WebhookDeliveries.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task AC3_a_receiver_that_is_down_neither_slows_nor_changes_the_action()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        await SeedEndpointsAsync(install);

        // Queuing contacts nobody: the endpoints' hosts do not even resolve, and the worker is off in tests.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Guid application = await pipeline.ApplicationAsync(sena, position);
        await pipeline.MovedAsync(sena, application, ApplicationStage.Interview);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        (await pipeline.StateAsync(application)).Stage.ShouldBe(ApplicationStage.Interview);
        (await QueuedAsync(install)).ShouldAllBe(q => q.Status == WebhookDeliveryStatus.Pending && q.Attempts == 0);
        (await TestTenants.QueryAsync(install.Factory, c => c.WebhookAttemptRecords.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(0);
    }
}
