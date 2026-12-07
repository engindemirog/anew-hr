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

    private static async Task<WebhookDeliveryStatus?> FinishAsync(PersistenceBed bed, ClaimedDelivery claimed, DeliveryFinish finish)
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
        (await FinishAsync(bed, stale, new DeliveryFinish(WebhookDeliveryStatus.Delivered, null, WebhookOutcome.Delivered, 200, Now.AddMinutes(2)))).ShouldBeNull("the claim was taken over");
        (await FinishAsync(bed, fresh, new DeliveryFinish(WebhookDeliveryStatus.Pending, Now.AddMinutes(3), WebhookOutcome.HttpStatus, 500, Now.AddMinutes(2)))).ShouldBe(WebhookDeliveryStatus.Pending);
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

    /// <summary>
    /// An endpoint with <paramref name="due"/> pending deliveries, stored for any organization: due one second apart, the
    /// last at <paramref name="dueAt"/>, so their order is the array's.
    /// </summary>
    private static async Task<(WebhookEndpoint Endpoint, WebhookDelivery[] Deliveries)> EndpointWithDueAsync(PersistenceBed bed, User creator, string name, int due, DateTimeOffset dueAt, WebhookOutcome? lastOutcome = null, DateTimeOffset? lastAttemptAt = null)
    {
        WebhookEndpoint endpoint = NewEndpoint(creator, name);
        WebhookEvent[] events = [.. Enumerable.Range(1, due).Select(n => NewEvent(creator.TenantId, $"A-{n:0000}", dueAt))];
        WebhookDelivery[] deliveries = [.. events.Select((e, n) => new WebhookDelivery(Guid.CreateVersion7(), creator.TenantId, e.Id, endpoint.Id, dueAt.AddSeconds(n - due + 1)))];
        await TestTenants.QueryAsync(bed.Factory, async c =>
        {
            c.Add(endpoint);
            c.AddRange(events);
            await c.SaveChangesAsync(Ct);
            c.AddRange(deliveries);
            await c.SaveChangesAsync(Ct);
            if (lastOutcome is { } outcome)
            {
                // The endpoint's last attempt (of its first delivery, earlier): what the claim reads as how it was served.
                c.Add(new WebhookAttemptRecord(Guid.CreateVersion7(), creator.TenantId, deliveries[0].Id, endpoint.Id, lastAttemptAt ?? Now.AddSeconds(-30), outcome, outcome == WebhookOutcome.HttpStatus ? 500 : null, 10_000));
            }

            return await c.SaveChangesAsync(Ct);
        });
        return (endpoint, deliveries);
    }

    /// <summary>
    /// Review round 1, M-1: nine endpoints of two organizations whose receivers time out, each with a backlog older than a
    /// third organization's one delivery, cannot hold every lane. The healthy endpoint is in the first claim; neither
    /// organization gets more than 2 lanes while another has deliveries ready; a timing-out endpoint gets 1 delivery a pass.
    /// </summary>
    [Fact]
    public async Task M1_slow_endpoints_of_two_organizations_never_hold_every_lane_and_a_third_organization_is_served_in_the_first_pass()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User acme = bed.Administrator;
        Tenant globexTenant = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User globex = await TestTenants.AddUserAsync(bed.Factory, globexTenant.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        Tenant initechTenant = await TestTenants.AddTenantAsync(bed.Factory, "Initech");
        User initech = await TestTenants.AddUserAsync(bed.Factory, initechTenant.Id, "Ilke Initech", "ilke@initech.test", Role.Admin);

        List<WebhookEndpoint> slow = [];
        for (int n = 0; n < 9; n++)
        {
            (WebhookEndpoint endpoint, _) = await EndpointWithDueAsync(bed, n < 5 ? acme : globex, $"Slow {n}", 30, Now.AddHours(-1).AddMinutes(n), WebhookOutcome.TimedOut);
            slow.Add(endpoint);
        }

        (WebhookEndpoint healthy, WebhookDelivery[] healthyDue) = await EndpointWithDueAsync(bed, initech, "Healthy", 1, Now);

        IReadOnlyList<ClaimedDelivery> first = await ClaimAsync(bed, Now);

        first.Select(c => c.Id).ShouldContain(healthyDue[0].Id, "the healthy endpoint is served in the first pass");
        first.GroupBy(c => c.TenantId).ShouldAllBe(g => g.Select(c => c.EndpointId).Distinct().Count() <= IWebhookDeliveryDirectory.LanesPerOrganization, "at most 2 lanes per organization while others have deliveries ready");
        first.Where(c => c.EndpointId != healthy.Id).GroupBy(c => c.EndpointId).ShouldAllBe(g => g.Count() == 1, "an endpoint whose last attempt timed out gets 1 delivery a pass");
        first.Select(c => c.TenantId).Distinct().Count().ShouldBe(3, "every organization with deliveries ready is served");

        // The next pass, while those lanes run (busy here, held in the database): the two organizations have their 2 lanes each.
        IReadOnlyList<ClaimedDelivery> second = await ClaimAsync(bed, Now.AddSeconds(5), busy: [.. first.Select(c => c.EndpointId).Distinct()]);
        second.ShouldBeEmpty("each organization still has its 2 lanes running while the other has deliveries ready");

        // Another process, which runs none of those lanes, sees them held in the database and keeps to the same cap.
        (await ClaimAsync(bed, Now.AddSeconds(5))).ShouldBeEmpty("lanes held in another process count too");
    }

    /// <summary>
    /// VERIFY round 3, F-9: turns across organizations. Five organizations with 2 ready endpoints each are more
    /// organization-turns than one pass's 8 endpoints; the first four have the oldest due deliveries. Every organization's
    /// first turn comes before any second turn, so each of the five gets an endpoint in the first pass (and none more than
    /// 2) — an organization's second lane never takes the place of another organization's first.
    /// </summary>
    [Fact]
    public async Task F9_five_organizations_with_2_ready_endpoints_each_all_get_an_endpoint_in_the_first_pass()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        List<User> admins = [bed.Administrator];
        foreach (string name in new[] { "Orion", "Lyra", "Vela", "Draco" })
        {
            Tenant tenant = await TestTenants.AddTenantAsync(bed.Factory, name);
            admins.Add(await TestTenants.AddUserAsync(bed.Factory, tenant.Id, $"Ada {name}", $"ada@{name.ToLowerInvariant()}.test", Role.Admin));
        }

        for (int o = 0; o < admins.Count; o++)
        {
            for (int n = 0; n < 2; n++)
            {
                // The last organization's deliveries are the newest; the others' are hours older.
                DateTimeOffset dueAt = o == admins.Count - 1 ? Now : Now.AddHours(-5 + o).AddMinutes(n);
                await EndpointWithDueAsync(bed, admins[o], $"Endpoint {o}-{n}", 3, dueAt);
            }
        }

        IReadOnlyList<ClaimedDelivery> first = await ClaimAsync(bed, Now, endpoints: 8);

        first.Select(c => c.EndpointId).Distinct().Count().ShouldBe(8, "the pass fills its 8 lanes");
        first.Select(c => c.TenantId).Distinct().ShouldBe(admins.Select(a => a.TenantId), ignoreOrder: true, "every organization gets an endpoint in the first pass");
        first.GroupBy(c => c.TenantId).ShouldAllBe(g => g.Select(c => c.EndpointId).Distinct().Count() <= IWebhookDeliveryDirectory.LanesPerOrganization, "at most 2 lanes per organization");
        await ShouldKeepTheLaneRulesAsync(bed, Now);
    }

    /// <summary>
    /// Plan A-20 (VERIFY round 2, F-8; replaces fix round 1's "alone, an organization uses every lane"): a lone
    /// organization never holds more than 2 lanes — not in this process, not with another process's claim — and takes its
    /// least recently served endpoints first, whatever their deliveries' due times.
    /// </summary>
    [Fact]
    public async Task A20_a_lone_organization_never_holds_more_than_2_lanes_and_takes_its_least_recently_served_endpoints_first()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User acme = bed.Administrator;
        List<WebhookEndpoint> endpoints = [];
        for (int n = 0; n < 5; n++)
        {
            // Endpoint 0 was served last but has the oldest due deliveries; endpoint 4 was served longest ago.
            (WebhookEndpoint endpoint, _) = await EndpointWithDueAsync(bed, acme, $"Endpoint {n}", 3, Now.AddMinutes(n - 5), WebhookOutcome.HttpStatus, Now.AddMinutes(-10 - (10 * n)));
            endpoints.Add(endpoint);
        }

        IReadOnlyList<ClaimedDelivery> first = await ClaimAsync(bed, Now, endpoints: 8);
        first.Select(c => c.EndpointId).Distinct().ShouldBe([endpoints[4].Id, endpoints[3].Id], ignoreOrder: true, "2 lanes, the endpoints served longest ago");
        await ShouldKeepTheLaneRulesAsync(bed, Now);

        (await ClaimAsync(bed, Now.AddSeconds(5), busy: [.. first.Select(c => c.EndpointId).Distinct()])).ShouldBeEmpty("alone, still 2 lanes in this process");
        (await ClaimAsync(bed, Now.AddSeconds(5))).ShouldBeEmpty("and in another process, which sees the 2 held");
        await ShouldKeepTheLaneRulesAsync(bed, Now.AddSeconds(5));
    }

    /// <summary>
    /// The lane rules of plan A-20, read from the database at <paramref name="at"/>: an organization holds at most 2
    /// endpoints with an unexpired held delivery, and each endpoint's held deliveries belong to one claim (one lane
    /// cluster-wide).
    /// </summary>
    private static async Task ShouldKeepTheLaneRulesAsync(PersistenceBed bed, DateTimeOffset at)
    {
        var held = await bed.ReadAsync(c => c.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.Status == WebhookDeliveryStatus.Pending && d.LeaseUntil != null && d.LeaseUntil > at)
            .Select(d => new { d.TenantId, d.EndpointId, d.LeaseToken })
            .ToListAsync(Ct));
        held.GroupBy(h => h.TenantId).ShouldAllBe(g => g.Select(h => h.EndpointId).Distinct().Count() <= IWebhookDeliveryDirectory.LanesPerOrganization, "at most 2 lanes per organization, every process counted");
        held.GroupBy(h => h.EndpointId).ShouldAllBe(g => g.Select(h => h.LeaseToken).Distinct().Count() == 1, "an endpoint is worked by one lane at a time, cluster-wide");
    }

    /// <summary>Five endpoints of one organization, each with <paramref name="due"/> deliveries due before <paramref name="at"/>.</summary>
    private static async Task<WebhookEndpoint[]> OrganizationWithDueAsync(PersistenceBed bed, User admin, string prefix, int due, DateTimeOffset at)
    {
        List<WebhookEndpoint> endpoints = [];
        for (int n = 0; n < 5; n++)
        {
            endpoints.Add((await EndpointWithDueAsync(bed, admin, $"{prefix} {n}", due, at)).Endpoint);
        }

        return [.. endpoints];
    }

    /// <summary>
    /// VERIFY round 2, F-8 (plan A-20), one process: organization A is briefly alone with five slow endpoints (their lanes
    /// stay busy), then B has deliveries ready, then C. A never takes more than 2 lanes, B gets its 2, and C is served in
    /// the very next pass — the lanes left free are never all taken by the first organizations to arrive.
    /// </summary>
    [Fact]
    public async Task F8_organizations_arriving_one_after_another_hold_2_lanes_each_and_the_third_is_served_in_the_next_pass()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User a = bed.Administrator;
        Tenant bTenant = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User b = await TestTenants.AddUserAsync(bed.Factory, bTenant.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        Tenant cTenant = await TestTenants.AddTenantAsync(bed.Factory, "Initech");
        User c = await TestTenants.AddUserAsync(bed.Factory, cTenant.Id, "Ilke Initech", "ilke@initech.test", Role.Admin);
        List<Guid> busy = [];

        async Task<IReadOnlyList<ClaimedDelivery>> PassAsync(DateTimeOffset at)
        {
            // As the dispatcher: the free lanes of this process, its busy endpoints; the claimed lanes stay busy (slow).
            IReadOnlyList<ClaimedDelivery> claimed = await ClaimAsync(bed, at, endpoints: 8 - busy.Count, busy: busy);
            busy.AddRange(claimed.Select(x => x.EndpointId).Distinct());
            await ShouldKeepTheLaneRulesAsync(bed, at);
            return claimed;
        }

        await OrganizationWithDueAsync(bed, a, "A", 15, Now);
        (await PassAsync(Now)).Select(x => x.EndpointId).Distinct().Count().ShouldBe(2, "A alone takes 2 lanes, not 5");

        await OrganizationWithDueAsync(bed, b, "B", 15, Now.AddSeconds(5));
        IReadOnlyList<ClaimedDelivery> second = await PassAsync(Now.AddSeconds(5));
        second.ShouldAllBe(x => x.TenantId == b.TenantId, "A already holds its 2 lanes");
        second.Select(x => x.EndpointId).Distinct().Count().ShouldBe(2);

        (_, WebhookDelivery[] cDue) = await EndpointWithDueAsync(bed, c, "C", 1, Now.AddSeconds(10));
        (await PassAsync(Now.AddSeconds(10))).Select(x => x.Id).ShouldBe([cDue[0].Id], "C is served in the next pass");
    }

    /// <summary>
    /// VERIFY round 2, F-8 (plan A-20), two processes sharing the database (each with its own busy lanes): the same
    /// arrivals. No endpoint is held by two claims at once, no organization holds more than 2 lanes in total, and C is
    /// served by the next claim of either process.
    /// </summary>
    [Fact]
    public async Task F8_two_processes_never_work_one_endpoint_at_once_nor_give_an_organization_more_than_2_lanes_in_total()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User a = bed.Administrator;
        Tenant bTenant = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        User b = await TestTenants.AddUserAsync(bed.Factory, bTenant.Id, "Gul Globex", "gul@globex.test", Role.Admin);
        Tenant cTenant = await TestTenants.AddTenantAsync(bed.Factory, "Initech");
        User c = await TestTenants.AddUserAsync(bed.Factory, cTenant.Id, "Ilke Initech", "ilke@initech.test", Role.Admin);
        List<Guid> one = [];
        List<Guid> two = [];

        async Task<IReadOnlyList<ClaimedDelivery>> PassAsync(List<Guid> busy, DateTimeOffset at)
        {
            IReadOnlyList<ClaimedDelivery> claimed = await ClaimAsync(bed, at, endpoints: 8 - busy.Count, busy: busy);
            busy.AddRange(claimed.Select(x => x.EndpointId).Distinct());
            await ShouldKeepTheLaneRulesAsync(bed, at);
            return claimed;
        }

        await OrganizationWithDueAsync(bed, a, "A", 15, Now);
        (await PassAsync(one, Now)).Select(x => x.EndpointId).Distinct().Count().ShouldBe(2);
        (await PassAsync(two, Now.AddSeconds(1))).ShouldBeEmpty("A holds its 2 lanes in the first process; its endpoints there are held");
        one.Intersect(two).ShouldBeEmpty();

        await OrganizationWithDueAsync(bed, b, "B", 15, Now.AddSeconds(5));
        (await PassAsync(two, Now.AddSeconds(5))).ShouldAllBe(x => x.TenantId == b.TenantId);
        (await PassAsync(one, Now.AddSeconds(6))).ShouldBeEmpty("A and B each hold 2 lanes, across both processes");
        one.Intersect(two).ShouldBeEmpty("no endpoint has a lane in both processes");

        (_, WebhookDelivery[] cDue) = await EndpointWithDueAsync(bed, c, "C", 1, Now.AddSeconds(10));
        (await PassAsync(one, Now.AddSeconds(10))).Select(x => x.Id).ShouldBe([cDue[0].Id], "C is served in the next pass");
    }

    /// <summary>
    /// VERIFY round 1, F-2, under plan A-20's rule: another process's live lease is respected. An endpoint with a delivery
    /// held by a claim gets no second lane, in this process or another (its deliveries not held wait for that lane), so a
    /// second claim within the lease takes another endpoint's delivery, and never a held one.
    /// </summary>
    [Fact]
    public async Task F2_a_second_claim_within_the_lease_never_takes_a_held_delivery()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        (WebhookEndpoint held, WebhookDelivery[] heldDue) = await EndpointWithDueAsync(bed, admin, "Never served", 15, Now.AddMinutes(-5));
        (WebhookEndpoint ready, WebhookDelivery[] readyDue) = await EndpointWithDueAsync(bed, admin, "Served before", 1, Now.AddMinutes(-1), WebhookOutcome.Delivered, Now.AddMinutes(-30));

        IReadOnlyList<ClaimedDelivery> first = await ClaimAsync(bed, Now, endpoints: 1);
        first.Select(c => c.Id).ShouldBe(heldDue.Take(10).Select(d => d.Id), ignoreOrder: true);

        IReadOnlyList<ClaimedDelivery> second = await ClaimAsync(bed, Now.AddSeconds(1), endpoints: 1);
        second.Select(c => c.Id).ShouldBe([readyDue[0].Id], "an endpoint with a delivery held gets no second lane; its five not held wait");

        (await ClaimAsync(bed, Now.AddSeconds(2), endpoints: 8)).ShouldBeEmpty("nothing ready but the held endpoint's");
        (await ClaimAsync(bed, Now.AddSeconds(119), endpoints: 8)).ShouldBeEmpty("everything is held for 2 minutes");
        held.Id.ShouldNotBe(ready.Id);
    }

    /// <summary>Review round 1, L-1: the claim holds for sending only while its lease outlasts one more attempt (10 s).</summary>
    [Fact]
    public async Task L1_a_claim_is_still_held_for_sending_only_while_its_lease_outlasts_one_more_attempt()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await EndpointWithDueAsync(bed, bed.Administrator, "Warehouse", 1, Now);
        ClaimedDelivery claimed = (await ClaimAsync(bed, Now)).ShouldHaveSingleItem();

        async Task<bool> HeldAt(DateTimeOffset now, Guid? token = null)
        {
            using IServiceScope scope = bed.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryDirectory>().StillHeldAsync(claimed.Id, token ?? claimed.LeaseToken, now, Ct);
        }

        (await HeldAt(Now)).ShouldBeTrue();
        (await HeldAt(Now.AddSeconds(109))).ShouldBeTrue("11 s of lease are left");
        (await HeldAt(Now.AddSeconds(110))).ShouldBeFalse("10 s left: an attempt could outlast the lease");
        (await HeldAt(Now.AddMinutes(3))).ShouldBeFalse("expired");
        (await HeldAt(Now, Guid.NewGuid())).ShouldBeFalse("another token");
    }

    /// <summary>
    /// VERIFY round 1, Info-5: the product never deletes an endpoint or a delivery (it marks them), so the database refuses
    /// it for every identity — a revoked right would be granted again by the rights applied after each migration run.
    /// </summary>
    [Fact]
    public async Task Info5_the_database_refuses_to_delete_an_endpoint_or_a_delivery()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        (WebhookEndpoint endpoint, WebhookDelivery[] due) = await EndpointWithDueAsync(bed, bed.Administrator, "Warehouse", 1, Now);
        foreach (string sql in new[] { $"DELETE FROM webhook_deliveries WHERE id = '{due[0].Id}'", $"DELETE FROM webhook_endpoints WHERE id = '{endpoint.Id}'" })
        {
            PostgresException asApp = Refused(await Should.ThrowAsync<Exception>(() => TestIdentities.ExecuteAsync(bed.ConnectionString, sql)));
            asApp.SqlState.ShouldBe("42501", sql);
            asApp.MessageText.ShouldEndWith("are never deleted", Case.Sensitive, sql);
            Refused(await Should.ThrowAsync<Exception>(() => bed.AsOwnerAsync(sql))).SqlState.ShouldBe("42501", sql);
        }

        // Still worked: a delivery is cancelled and an endpoint marked deleted by updates.
        (await TestIdentities.ExecuteAsync(bed.ConnectionString, $"UPDATE webhook_deliveries SET status = 'Cancelled' WHERE id = '{due[0].Id}'")).ShouldBe(1);
        (await bed.ReadAsync(c => c.WebhookEndpoints.CountAsync(Ct))).ShouldBe(1);
    }
}
