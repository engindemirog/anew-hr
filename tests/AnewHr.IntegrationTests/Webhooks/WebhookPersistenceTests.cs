using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>
/// Spec 0024 on PostgreSQL, statement by statement: the three record tables refuse every rewrite, the tables check what
/// the domain checks, and the delivery directory claims, holds and finishes deliveries across organizations on each
/// delivery's own tenant.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhookPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    internal static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static WebhookEndpoint NewEndpoint(User creator, string name = "Warehouse", bool created = true, bool stageChanged = true, string url = "https://hooks.example.test/in") =>
        new(Guid.CreateVersion7(), creator.TenantId, name, url, created, stageChanged, "w1.c2VhbGVk", creator.Id, Now);

    internal static WebhookEvent NewEvent(Guid tenantId, string candidate = "A-0001", DateTimeOffset? at = null) =>
        WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), tenantId, at ?? Now, "POZ-2026-001", candidate, ApplicationStage.Screening);

    private static PostgresException Refused(Exception exception) =>
        exception as PostgresException ?? exception.InnerException as PostgresException ?? throw new ShouldAssertException($"Not a database refusal: {exception}");

    [Fact]
    public async Task AC7_the_change_event_and_attempt_record_tables_refuse_update_delete_and_truncate()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        WebhookEndpoint endpoint = NewEndpoint(admin);
        WebhookEvent webhookEvent = NewEvent(admin.TenantId);
        var delivery = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, webhookEvent.Id, endpoint.Id, Now);
        await bed.StoreAsync(endpoint, webhookEvent);
        await bed.StoreAsync(delivery);
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IWebhookEndpointChangeLog>().Append(new WebhookEndpointChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, endpoint.Id, WebhookEndpointChangeKind.Registered, Now));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        await bed.StoreAsync(new WebhookAttemptRecord(Guid.CreateVersion7(), admin.TenantId, delivery.Id, endpoint.Id, Now, WebhookOutcome.HttpStatus, 500, 12));

        foreach (string table in new[] { "webhook_endpoint_change_records", "webhook_events", "webhook_attempt_records" })
        {
            foreach (string sql in new[] { $"UPDATE {table} SET tenant_id = tenant_id", $"DELETE FROM {table}", $"TRUNCATE {table} CASCADE" })
            {
                // As the owner, who holds every right: what refuses is the table's own trigger (Known traps, spec 0012).
                PostgresException error = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(sql));
                error.SqlState.ShouldBe("42501", sql);
                error.MessageText.ShouldEndWith("is append-only", Case.Sensitive, sql);
            }
        }

        // The endpoints and the queue are ordinary tables: they are worked (plan A-5).
        (await bed.AsOwnerAsync("UPDATE webhook_deliveries SET attempts = 1")).ShouldBe(1);
        (await bed.AsOwnerAsync("UPDATE webhook_endpoints SET name = 'Renamed'")).ShouldBe(1);
        (await bed.ReadAsync(c => c.WebhookAttemptRecords.SingleAsync(Ct))).StatusCode.ShouldBe(500);
        (await bed.ReadAsync(c => c.WebhookEvents.SingleAsync(Ct))).CandidateBusinessId.ShouldBe("A-0001");
        (await bed.ReadAsync(c => c.WebhookEndpointChangeRecords.SingleAsync(Ct))).Kind.ShouldBe(WebhookEndpointChangeKind.Registered);
    }

    [Fact]
    public async Task AC1_the_endpoint_table_checks_events_secret_and_a_unique_name_among_endpoints_not_deleted()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        WebhookEndpoint first = NewEndpoint(admin, "Warehouse");
        await bed.StoreAsync(first);

        // Case ignored: a second "WAREHOUSE" is refused while the first is not deleted.
        Refused(await Should.ThrowAsync<Exception>(() => bed.StoreAsync(NewEndpoint(admin, "WAREHOUSE")))).SqlState.ShouldBe("23505");
        string id = first.Id.ToString();
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync($"UPDATE webhook_endpoints SET sends_application_created = false, sends_stage_changed = false WHERE id = '{id}'"))).ConstraintName.ShouldBe("ck_webhook_endpoints_events");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync($"UPDATE webhook_endpoints SET sealed_secret = NULL WHERE id = '{id}'"))).ConstraintName.ShouldBe("ck_webhook_endpoints_secret");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync($"UPDATE webhook_endpoints SET status = 'Deleted' WHERE id = '{id}'"))).ConstraintName.ShouldBe("ck_webhook_endpoints_secret");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync($"UPDATE webhook_endpoints SET status = 'Gone' WHERE id = '{id}'"))).ConstraintName.ShouldBe("ck_webhook_endpoints_status");

        // Deleting destroys the secret and frees the name.
        (await bed.AsOwnerAsync($"UPDATE webhook_endpoints SET status = 'Deleted', sealed_secret = NULL, status_changed_at = now(), status_changed_by_user_id = created_by_user_id WHERE id = '{id}'")).ShouldBe(1);
        await bed.StoreAsync(NewEndpoint(admin, "WAREHOUSE"));
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(bed.ConnectionString), "SELECT count(*) FROM webhook_endpoints WHERE sealed_secret IS NULL")).ShouldBe(["1"]);
    }

    [Fact]
    public async Task AC4_an_event_holds_the_stage_columns_of_its_type_only_and_one_delivery_per_endpoint()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        WebhookEndpoint endpoint = NewEndpoint(admin);
        WebhookEvent webhookEvent = NewEvent(admin.TenantId);
        await bed.StoreAsync(endpoint, webhookEvent);
        string tenant = admin.TenantId.ToString();
        string insert = "INSERT INTO webhook_events (id, tenant_id, type, occurred_at, position_business_id, candidate_business_id, stage, from_stage, to_stage) VALUES (gen_random_uuid(), '" + tenant + "', {0}, now(), 'POZ-2026-001', 'A-0001', {1}, {2}, {3})";
        foreach (string values in new[] { "'ApplicationCreated', NULL, NULL, NULL", "'ApplicationCreated', 'Screening', 'Screening', NULL", "'ApplicationStageChanged', NULL, 'Screening', NULL", "'ApplicationStageChanged', NULL, 'Offer', 'Offer'", "'ApplicationStageChanged', 'Offer', 'Screening', 'Interview'" })
        {
            string[] parts = values.Split(", ");
            Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insert, parts[0], parts[1], parts[2], parts[3])))).ConstraintName.ShouldBe("ck_webhook_events_stages", values);
        }

        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insert, "'ApplicationCreated'", "'Hired'", "NULL", "NULL")))).ConstraintName.ShouldBe("ck_webhook_events_stage_codes");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insert, "'PositionOpened'", "'Screening'", "NULL", "NULL")))).ConstraintName.ShouldBeOneOf("ck_webhook_events_type", "ck_webhook_events_stages");

        await bed.StoreAsync(new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, webhookEvent.Id, endpoint.Id, Now));
        Refused(await Should.ThrowAsync<Exception>(() => bed.StoreAsync(new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, webhookEvent.Id, endpoint.Id, Now)))).SqlState.ShouldBe("23505");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync("UPDATE webhook_deliveries SET attempts = 7"))).ConstraintName.ShouldBe("ck_webhook_deliveries_attempts");
        Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync("UPDATE webhook_deliveries SET lease_until = now()"))).ConstraintName.ShouldBe("ck_webhook_deliveries_lease");
    }

    private static async Task<IReadOnlyList<ClaimedDelivery>> ClaimAsync(PersistenceBed bed, DateTimeOffset now, int endpoints = 8, int perEndpoint = 10, IReadOnlyCollection<Guid>? busy = null)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().ClaimAsync(now, endpoints, perEndpoint, busy ?? [], Ct);
    }

    private static async Task<bool> FinishAsync(PersistenceBed bed, ClaimedDelivery claimed, DeliveryFinish finish)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().FinishAsync(
            claimed.Id, claimed.LeaseToken, finish, new WebhookAttemptRecord(Guid.CreateVersion7(), claimed.TenantId, claimed.Id, claimed.EndpointId, finish.At, finish.Outcome, finish.StatusCode, 5), Ct);
    }

    [Fact]
    public async Task AC5_a_claim_holds_due_deliveries_of_active_endpoints_of_every_organization_for_2_minutes_and_a_finish_needs_its_token()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User gul = await TestTenants.AddUserAsync(bed.Factory, globex.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        WebhookEndpoint ours = NewEndpoint(admin);
        WebhookEndpoint disabled = NewEndpoint(admin, "Disabled");
        WebhookEndpoint theirs = NewEndpoint(gul, "Theirs");
        WebhookEvent ourEvent = NewEvent(admin.TenantId);
        WebhookEvent laterEvent = NewEvent(admin.TenantId, "A-0002");
        WebhookEvent theirEvent = NewEvent(gul.TenantId);
        await bed.StoreAsync(ours, disabled, ourEvent, laterEvent);
        await TestTenants.QueryAsync(bed.Factory, async c =>
        {
            c.AddRange(theirs, theirEvent);
            return await c.SaveChangesAsync(Ct);
        });
        var due = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, ourEvent.Id, ours.Id, Now);
        var notYetDue = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, laterEvent.Id, ours.Id, Now.AddMinutes(3));
        var ofDisabled = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, ourEvent.Id, disabled.Id, Now);
        var theirDue = new WebhookDelivery(Guid.CreateVersion7(), gul.TenantId, theirEvent.Id, theirs.Id, Now);

        // A delivery of one organization pointing at another organization's endpoint is never claimed (joined on its tenant).
        var crossed = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, ourEvent.Id, theirs.Id, Now);
        await TestTenants.QueryAsync(bed.Factory, async c =>
        {
            c.AddRange(due, notYetDue, ofDisabled, theirDue, crossed);
            return await c.SaveChangesAsync(Ct);
        });
        await bed.AsOwnerAsync($"UPDATE webhook_endpoints SET status = 'Disabled', status_changed_at = now(), status_changed_by_user_id = created_by_user_id WHERE id = '{disabled.Id}'");

        IReadOnlyList<ClaimedDelivery> claimed = await ClaimAsync(bed, Now);
        claimed.Select(c => c.Id).ShouldBe([due.Id, theirDue.Id], ignoreOrder: true);
        claimed.Single(c => c.Id == due.Id).Event.CandidateBusinessId.ShouldBe("A-0001");
        claimed.Single(c => c.Id == due.Id).Url.ShouldBe(ours.Url);
        (await ClaimAsync(bed, Now.AddSeconds(119))).ShouldBeEmpty("held for 2 minutes");

        // A claim not finished within 2 minutes is taken again, under a new token; the old token's finish changes nothing.
        IReadOnlyList<ClaimedDelivery> again = await ClaimAsync(bed, Now.AddMinutes(2));
        again.Select(c => c.Id).ShouldBe([due.Id, theirDue.Id], ignoreOrder: true);
        ClaimedDelivery stale = claimed.Single(c => c.Id == due.Id);
        ClaimedDelivery fresh = again.Single(c => c.Id == due.Id);
        fresh.LeaseToken.ShouldNotBe(stale.LeaseToken);
        (await FinishAsync(bed, stale, new DeliveryFinish(WebhookDeliveryStatus.Delivered, null, WebhookOutcome.Delivered, 200, Now.AddMinutes(2)))).ShouldBeFalse();
        (await FinishAsync(bed, fresh, new DeliveryFinish(WebhookDeliveryStatus.Pending, Now.AddMinutes(3), WebhookOutcome.HttpStatus, 500, Now.AddMinutes(2)))).ShouldBeTrue();
        WebhookDelivery stored = await bed.ReadAsync(c => c.WebhookDeliveries.AsNoTracking().SingleAsync(d => d.Id == due.Id, Ct));
        (stored.Status, stored.Attempts, stored.NextAttemptAt, stored.LastOutcome, stored.LastStatusCode, stored.LeaseToken).ShouldBe(
            (WebhookDeliveryStatus.Pending, 1, Now.AddMinutes(3), (WebhookOutcome?)WebhookOutcome.HttpStatus, (int?)500, (Guid?)null));
        (await bed.ReadAsync(c => c.WebhookAttemptRecords.IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(2, "both attempts are recorded, the stale one too");
        (await ClaimAsync(bed, Now.AddMinutes(2).AddSeconds(59))).ShouldBeEmpty("due again after its wait");
        (await ClaimAsync(bed, Now.AddMinutes(3))).Select(c => c.Id).ShouldBe([due.Id, notYetDue.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task AC6_a_claim_never_gives_an_endpoint_more_than_its_minute_budget_leaves_and_skips_busy_endpoints()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        WebhookEndpoint busy = NewEndpoint(admin, "Busy");
        WebhookEndpoint other = NewEndpoint(admin, "Other");
        WebhookEvent[] events = [.. Enumerable.Range(1, 70).Select(n => NewEvent(admin.TenantId, $"A-{n:0000}"))];
        await bed.StoreAsync([busy, other, .. events]);
        await bed.StoreAsync([.. events.Select(e => new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, e.Id, busy.Id, Now)), new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, events[0].Id, other.Id, Now)]);

        // 55 attempts in the last minute: 5 are left of the 60.
        WebhookDelivery any = await bed.ReadAsync(c => c.WebhookDeliveries.FirstAsync(d => d.EndpointId == busy.Id, Ct));
        await bed.StoreAsync([.. Enumerable.Range(0, 55).Select(n => new WebhookAttemptRecord(Guid.CreateVersion7(), admin.TenantId, any.Id, busy.Id, Now.AddSeconds(-59 + n), WebhookOutcome.HttpStatus, 500, 1))]);

        (await ClaimAsync(bed, Now, busy: [other.Id])).Select(c => c.EndpointId).ShouldBe(Enumerable.Repeat(busy.Id, 5));
        (await ClaimAsync(bed, Now)).Select(c => c.EndpointId).ShouldBe([other.Id], "the held ones count until they finish");

        // A minute after the oldest attempts, they no longer count; at most 10 per endpoint per claim.
        (await ClaimAsync(bed, Now.AddMinutes(2), perEndpoint: 10)).Count(c => c.EndpointId == busy.Id).ShouldBe(10);
    }
}
