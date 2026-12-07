using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Integrations;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Webhooks;

/// <summary>Spec 0024, AC-1, AC-2 (registration) and AC-8 through the API: register, list, disable, enable, delete and every refusal.</summary>
[Trait("Category", "Integration")]
public sealed class WebhookEndpointsEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JsonElement Single(ApiResult list, Guid id) =>
        list.Json.GetProperty("endpoints").EnumerateArray().Single(e => e.GetProperty("id").GetGuid() == id);

    [Fact]
    public async Task AC1_register_answers_the_secret_once_with_no_store_and_the_list_shows_the_address_without_its_query_string()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        string ada = await install.TokenAsync();
        DateTimeOffset at = install.Clock.GetUtcNow();

        ApiResult registered = await api.RegisterAsync(ada, "  Reporting warehouse  ", events: ["ApplicationStageChanged"]);

        registered.Status.ShouldBe(HttpStatusCode.OK, registered.Body);
        registered.CacheControl.ShouldBe("no-store");
        Guid id = registered.Json.GetProperty("id").GetGuid();
        string secret = registered.Json.GetProperty("secret").GetString()!;
        secret.ShouldMatch("^anhr_whsec_[A-Za-z0-9_-]{43}$");

        ApiResult list = await api.ListAsync(ada);
        list.Status.ShouldBe(HttpStatusCode.OK);
        list.CacheControl.ShouldBe("no-store");
        list.Json.GetProperty("maxEndpoints").GetInt32().ShouldBe(5);
        JsonElement item = Single(list, id);
        item.GetProperty("name").GetString().ShouldBe("Reporting warehouse");
        item.GetProperty("address").GetString().ShouldBe("https://hooks.example.test/in?…");
        item.GetProperty("events").EnumerateArray().Select(e => e.GetString()).ShouldBe(["ApplicationStageChanged"]);
        item.GetProperty("createdByName").GetString().ShouldBe("Ada Admin");
        item.GetProperty("createdAt").GetDateTimeOffset().ShouldBe(at);
        item.GetProperty("status").GetString().ShouldBe("Active");
        item.GetProperty("lastDeliveryAt").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("lastDeliveryStatus").ValueKind.ShouldBe(JsonValueKind.Null);
        list.Body.ShouldNotContain("QUERYSECRET");
        list.Body.ShouldNotContain(secret[11..]);
        list.Body.ShouldNotContain("w1.");

        // Stored: the full address, the secret sealed (not the text), and one registration record without address or secret.
        WebhookEndpoint stored = (await api.EndpointsAsync()).Single();
        stored.Url.ShouldBe(WebhookApi.Address);
        stored.SealedSecret!.ShouldStartWith("w1.");
        stored.SealedSecret.ShouldNotContain(secret[11..]);
        (stored.SendsApplicationCreated, stored.SendsStageChanged).ShouldBe((false, true));
        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IWebhookSecretSealer>().Unseal(stored.SealedSecret, install.AcmeId, id)!.Reveal().ShouldBe(secret);
        }

        (await api.ChangeRecordsAsync()).Select(r => (r.EndpointId, r.Kind, r.ActorUserId, r.At)).ShouldBe([(id, WebhookEndpointChangeKind.Registered, install.Ada.Id, at)]);
    }

    [Fact]
    public async Task AC1_refusals_store_nothing_and_ask_no_code()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        string ada = await install.TokenAsync();

        async Task Refused(ApiResult answer, string field, string code)
        {
            answer.Status.ShouldBe(HttpStatusCode.BadRequest, answer.Body);
            answer.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldContain(code, answer.Body);
            (await api.EndpointsAsync()).ShouldBeEmpty();
        }

        await Refused(await api.RegisterAsync(ada, "   ", code: "000000"), "name", "validation.required");
        await Refused(await api.RegisterAsync(ada, new string('a', 101), code: "000000"), "name", "validation.too-long");
        await Refused(await api.RegisterAsync(ada, "Line one\nline two", code: "000000"), "name", "webhooks.name-line-break");
        await Refused(await api.RegisterAsync(ada, url: "http://hooks.example.test/in", code: "000000"), "url", "webhooks.address-not-https");
        await Refused(await api.RegisterAsync(ada, url: "https://u:p@hooks.example.test/in", code: "000000"), "url", "webhooks.address-user-info");
        await Refused(await api.RegisterAsync(ada, url: "https://hooks.example.test/in#x", code: "000000"), "url", "webhooks.address-fragment");
        await Refused(await api.RegisterAsync(ada, url: "https://hooks.example.test/" + new string('a', 2048), code: "000000"), "url", "validation.too-long");
        await Refused(await api.RegisterAsync(ada, events: [], code: "000000"), "events", "webhooks.event-required");
        await Refused(await api.RegisterAsync(ada, events: ["PositionOpened"], code: "000000"), "events", "webhooks.event-unknown");
        await Refused(await api.RegisterAsync(ada, code: ""), "code", "validation.required");
        (await api.ChangeRecordsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://127.0.0.1/in", "webhooks.address-not-allowed")]
    [InlineData("https://169.254.169.254/latest/meta-data", "webhooks.address-not-allowed")]
    [InlineData("https://[::ffff:10.0.0.1]/in", "webhooks.address-not-allowed")]
    [InlineData("https://localhost/in", "webhooks.address-not-allowed")]
    [InlineData("https://internal.example.test/in", "webhooks.address-not-allowed")]
    [InlineData("https://mixed.example.test/in", "webhooks.address-not-allowed")]
    [InlineData("https://nowhere.example.test/in", "webhooks.host-not-found")]
    public async Task AC2_a_destination_that_is_not_a_public_internet_address_is_refused_before_any_code_is_counted(string url, string code)
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        api.Resolver.Set("internal.example.test", IPAddress.Parse("10.0.0.5"));
        api.Resolver.Set("mixed.example.test", TestHostResolver.Public, IPAddress.Parse("192.168.1.1"));
        string ada = await install.TokenAsync();

        ApiResult refused = await api.RegisterAsync(ada, url: url, code: "000000");

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, code));
        refused.Body.ShouldNotContain(url);
        (await api.EndpointsAsync()).ShouldBeEmpty();
        for (int i = 0; i < 5; i++)
        {
            (await api.RegisterAsync(ada, url: url, code: "000000")).Code.ShouldBe(code, "a refused address costs no attempt on the lock");
        }

        (await install.Auth.SignInAsync("ada@acme.test")).Status.ShouldNotBe(HttpStatusCode.Locked);
    }

    [Fact]
    public async Task AC1_a_wrong_code_counts_on_the_sign_in_lock_and_a_code_is_accepted_once()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        string ada = await install.TokenAsync();

        ApiResult wrong = await api.RegisterAsync(ada, code: "000000");
        (wrong.Status, wrong.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"));
        for (int i = 2; i <= 5; i++)
        {
            (await api.RegisterAsync(ada, code: "000000")).Code.ShouldBe("auth.invalid-code", $"attempt {i}");
        }

        ApiResult locked = await api.RegisterAsync(ada);
        (locked.Status, locked.Code).ShouldBe((HttpStatusCode.Locked, "auth.locked"));
        (await install.Auth.SignInAsync("ada@acme.test")).Status.ShouldBe(HttpStatusCode.Locked, "the same lock as sign-in");
        (await api.EndpointsAsync()).ShouldBeEmpty();

        install.Clock.Advance(TimeSpan.FromMinutes(15));
        ada = await install.TokenAsync();
        string code = install.Code();
        (await api.RegisterAsync(ada, "First", code: code)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult again = await api.RegisterAsync(ada, "Second", code: code);
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"));
        (await api.EndpointsAsync()).Select(e => e.Name).ShouldBe(["First"]);
    }

    [Fact]
    public async Task AC1_names_are_unique_among_endpoints_not_deleted_case_ignored_and_a_sixth_is_refused()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        string ada = await install.TokenAsync();
        (Guid first, _) = await api.RegisteredAsync("Warehouse");

        ApiResult taken = await api.RegisterAsync(ada, "  WAREHOUSE  ", code: "000000");
        (taken.Status, taken.Code).ShouldBe((HttpStatusCode.Conflict, "webhooks.name-taken"));
        (await api.DisableAsync(ada, first)).Status.ShouldBe(HttpStatusCode.OK);
        (await api.RegisterAsync(ada, "warehouse", code: "000000")).Code.ShouldBe("webhooks.name-taken", "a disabled endpoint keeps its name");
        (await api.DeleteAsync(ada, first)).Status.ShouldBe(HttpStatusCode.OK);
        (Guid second, _) = await api.RegisteredAsync("warehouse");

        for (int i = 2; i <= 5; i++)
        {
            await api.RegisteredAsync($"Endpoint {i}");
        }

        ApiResult sixth = await api.RegisterAsync(await install.TokenAsync(), "Endpoint 6", code: "000000");
        (sixth.Status, sixth.Code).ShouldBe((HttpStatusCode.Conflict, "webhooks.limit"));
        (await api.DisableAsync(await install.TokenAsync(), second)).Status.ShouldBe(HttpStatusCode.OK);
        (await api.RegisterAsync(await install.TokenAsync(), "Endpoint 6", code: "000000")).Code.ShouldBe("webhooks.limit", "a disabled endpoint counts");
        (await api.DeleteAsync(await install.TokenAsync(), second)).Status.ShouldBe(HttpStatusCode.OK);
        await api.RegisteredAsync("Endpoint 6");
        (await api.EndpointsAsync()).Count(e => e.Status != WebhookEndpointStatus.Deleted).ShouldBe(5);
    }

    [Fact]
    public async Task AC1_two_administrators_registering_the_fifth_and_sixth_endpoint_at_once_leave_five()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        string ada = await install.TokenAsync();
        string ali = await install.TokenAsync("ali@acme.test");
        for (int i = 0; i < 4; i++)
        {
            await api.RegisteredAsync($"Endpoint {i}");
        }

        string adaCode = install.Code();
        string aliCode = install.Code("ali@acme.test");
        ApiResult[] both = await Task.WhenAll(
            api.RegisterAsync(ada, "Ada's fifth", code: adaCode),
            api.RegisterAsync(ali, "Ali's fifth", code: aliCode, email: "ali@acme.test"));

        both.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        both.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("webhooks.limit");
        (await api.EndpointsAsync()).Count.ShouldBe(5);
    }

    /// <summary>A queued event with one pending delivery to <paramref name="endpointId"/>, stored straight in the database.</summary>
    private static async Task<Guid> QueuedDeliveryAsync(IntegrationInstall install, Guid endpointId)
    {
        DateTimeOffset now = install.Clock.GetUtcNow();
        WebhookEvent queued = WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), install.AcmeId, now, "POZ-2026-001", "A-0001", ApplicationStage.Screening);
        var delivery = new WebhookDelivery(Guid.CreateVersion7(), install.AcmeId, queued.Id, endpointId, now);
        await install.SeedAsync(queued);
        await install.SeedAsync(delivery);
        return delivery.Id;
    }

    [Fact]
    public async Task AC8_disable_cancels_pending_deliveries_enable_needs_a_code_and_delete_destroys_the_secret_and_keeps_the_log()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        (Guid id, _) = await api.RegisteredAsync();
        Guid pending = await QueuedDeliveryAsync(install, id);
        install.Clock.Advance(TimeSpan.FromHours(1));
        string ali = await install.TokenAsync("ali@acme.test");
        DateTimeOffset disabledAt = install.Clock.GetUtcNow();

        // Disable: no code; the pending delivery is cancelled; who and when are shown.
        ApiResult disabled = await api.DisableAsync(ali, id);
        disabled.Status.ShouldBe(HttpStatusCode.OK, disabled.Body);
        disabled.CacheControl.ShouldBe("no-store");
        (await api.DeliveryRowsAsync()).Single(d => d.Id == pending).Status.ShouldBe(WebhookDeliveryStatus.Cancelled);
        JsonElement item = Single(await api.ListAsync(ali), id);
        (item.GetProperty("status").GetString(), item.GetProperty("statusChangedByName").GetString(), item.GetProperty("statusChangedAt").GetDateTimeOffset())
            .ShouldBe(("Disabled", "Ali Admin", disabledAt));
        (await api.DisableAsync(ali, id)).Code.ShouldBe("webhooks.already-changed");
        install.Clock.Advance(TimeSpan.FromMinutes(1));

        // Enable: a wrong code is refused and changes nothing; a current one enables.
        ApiResult wrong = await api.EnableAsync(ali, id, "000000");
        (wrong.Status, wrong.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"));
        Single(await api.ListAsync(ali), id).GetProperty("status").GetString().ShouldBe("Disabled");
        ApiResult enabled = await api.EnableAsync(ali, id, email: "ali@acme.test");
        enabled.Status.ShouldBe(HttpStatusCode.OK, enabled.Body);
        Single(await api.ListAsync(ali), id).GetProperty("status").GetString().ShouldBe("Active");
        (await api.DeliveryRowsAsync()).Single(d => d.Id == pending).Status.ShouldBe(WebhookDeliveryStatus.Cancelled, "nothing missed is sent");
        (await api.EnableAsync(ali, id, email: "ali@acme.test")).Code.ShouldBe("webhooks.already-changed");

        // Delete: no code; the pending delivery is cancelled, the secret destroyed, the log kept.
        install.Clock.Advance(TimeSpan.FromMinutes(1));
        Guid second = await QueuedDeliveryAsync(install, id);
        ApiResult deleted = await api.DeleteAsync(ali, id);
        deleted.Status.ShouldBe(HttpStatusCode.OK, deleted.Body);
        (await api.DeliveryRowsAsync()).Single(d => d.Id == second).Status.ShouldBe(WebhookDeliveryStatus.Cancelled);
        WebhookEndpoint stored = (await api.EndpointsAsync()).Single();
        (stored.Status, stored.SealedSecret).ShouldBe((WebhookEndpointStatus.Deleted, null));
        stored.StatusChangedByUserId.ShouldNotBe(install.Ada.Id, "Ali deleted it");
        Single(await api.ListAsync(ali), id).GetProperty("status").GetString().ShouldBe("Deleted");
        ApiResult log = await api.DeliveriesAsync(ali, id);
        log.Status.ShouldBe(HttpStatusCode.OK, log.Body);
        log.Json.GetProperty("deliveries").GetArrayLength().ShouldBe(2);

        // A deleted endpoint cannot be enabled, disabled or deleted again.
        foreach (ApiResult again in new[] { await api.DisableAsync(ali, id), await api.DeleteAsync(ali, id), await api.EnableAsync(ali, id, "000000") })
        {
            (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "webhooks.deleted"));
        }

        (await api.ChangeRecordsAsync()).Select(r => r.Kind).ShouldBe(
            [WebhookEndpointChangeKind.Registered, WebhookEndpointChangeKind.Disabled, WebhookEndpointChangeKind.Enabled, WebhookEndpointChangeKind.Deleted]);
    }

    [Fact]
    public async Task AC8_enabling_judges_the_address_again()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        (Guid id, _) = await api.RegisteredAsync();
        string ada = await install.TokenAsync();
        (await api.DisableAsync(ada, id)).Status.ShouldBe(HttpStatusCode.OK);

        api.Resolver.Set(TestHostResolver.Hooks, IPAddress.Parse("10.0.0.5"));
        ApiResult refused = await api.EnableAsync(ada, id, "000000");
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "webhooks.address-not-allowed"));
        Single(await api.ListAsync(ada), id).GetProperty("status").GetString().ShouldBe("Disabled");
    }

    [Fact]
    public async Task AC8_every_other_role_is_refused_every_webhook_request_and_another_organization_s_endpoint_is_not_found()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        var api = new WebhookApi(install);
        (Guid id, _) = await api.RegisteredAsync();
        foreach (string email in IntegrationInstall.OtherRoles)
        {
            string token = await install.TokenAsync(email);
            foreach ((string name, ApiResult answer) in new[]
            {
                ("list", await api.ListAsync(token)),
                ("register", await api.RegisterAsync(token, "Mine", code: "123456")),
                ("disable", await api.DisableAsync(token, id)),
                ("enable", await api.EnableAsync(token, id, "123456")),
                ("delete", await api.DeleteAsync(token, id)),
                ("deliveries", await api.DeliveriesAsync(token, id)),
            })
            {
                (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), $"{email} {name}");
                answer.Body.ShouldNotContain("Warehouse");
            }
        }

        foreach (ApiResult answer in new[] { await api.ListAsync(null), await api.RegisterAsync(null, code: "123456"), await api.DisableAsync(null, id), await api.DeliveriesAsync(null, id) })
        {
            answer.Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        string gul = await install.TokenAsync("gul@globex.test");
        foreach (Guid target in new[] { id, Guid.CreateVersion7() })
        {
            (await api.DisableAsync(gul, target)).Status.ShouldBe(HttpStatusCode.NotFound);
            (await api.EnableAsync(gul, target, "123456")).Status.ShouldBe(HttpStatusCode.NotFound);
            (await api.DeleteAsync(gul, target)).Status.ShouldBe(HttpStatusCode.NotFound);
            (await api.DeliveriesAsync(gul, target)).Status.ShouldBe(HttpStatusCode.NotFound);
        }

        (await api.ListAsync(gul)).Json.GetProperty("endpoints").GetArrayLength().ShouldBe(0);
        (await api.EndpointsAsync()).Single().Status.ShouldBe(WebhookEndpointStatus.Active);
        (await api.ChangeRecordsAsync()).Count.ShouldBe(1);
    }
}
