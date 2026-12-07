using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>Spec 0023, AC-1 and AC-2 through the API: creating, listing and revoking keys, and every refusal.</summary>
[Trait("Category", "Integration")]
public sealed class IntegrationKeysEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static JsonElement Single(ApiResult list, Guid id) =>
        list.Json.GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("id").GetGuid() == id);

    [Fact]
    public async Task AC1_each_expiry_creates_a_key_shown_once_with_no_store_and_listed_without_its_secret()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        var created = new List<(Guid Id, string Key, int Days, DateTimeOffset At, string[] Permissions)>();
        foreach ((int days, string[] permissions) in new[] { (30, new[] { "ReadPositions" }), (90, ["ReadApplications"]), (180, ["ReadPositions", "ReadApplications"]), (365, ["ReadApplications", "ReadPositions"]) })
        {
            string code = install.Code();
            DateTimeOffset at = install.Clock.GetUtcNow();
            ApiResult answer = await install.CreateAsync(ada, $"Warehouse {days}", permissions, days, code);
            answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
            answer.CacheControl.ShouldBe("no-store");
            string key = answer.Json.GetProperty("key").GetString()!;
            key.ShouldMatch("^anhr_[0-9A-HJKMNP-TV-Z]{12}_[A-Za-z0-9_-]{43}$");
            created.Add((answer.Json.GetProperty("id").GetGuid(), key, days, at, permissions));
            install.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        ApiResult list = await install.ListAsync(ada);
        list.Status.ShouldBe(HttpStatusCode.OK);
        list.CacheControl.ShouldBe("no-store");
        list.Json.GetProperty("maxActive").GetInt32().ShouldBe(10);
        foreach ((Guid id, string key, int days, DateTimeOffset at, string[] permissions) in created)
        {
            JsonElement item = Single(list, id);
            item.GetProperty("name").GetString().ShouldBe($"Warehouse {days}");
            item.GetProperty("publicId").GetString().ShouldBe(key.Substring(5, 12));
            item.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ShouldBe(permissions, ignoreOrder: true);
            item.GetProperty("createdByName").GetString().ShouldBe("Ada Admin");
            item.GetProperty("createdAt").GetDateTimeOffset().ShouldBe(at);
            item.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(at.AddDays(days));
            item.GetProperty("lastUsedAt").ValueKind.ShouldBe(JsonValueKind.Null);
            item.GetProperty("status").GetString().ShouldBe("Active");
            list.Body.ShouldNotContain(key[18..]);
            list.Body.ShouldNotContain(key);
        }

        // Newest first among the active keys.
        list.Json.GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("id").GetGuid()).ShouldBe(created.Select(c => c.Id).Reverse());
        (await install.ChangeRecordsAsync()).Select(r => (r.KeyId, r.Kind, r.ActorUserId)).ShouldBe(created.Select(c => (c.Id, IntegrationKeyChangeKind.Created, install.Ada.Id)));
    }

    [Fact]
    public async Task AC1_refusals_store_nothing()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        async Task Refused(ApiResult answer, string field, string code)
        {
            answer.Status.ShouldBe(HttpStatusCode.BadRequest, answer.Body);
            answer.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldContain(code, answer.Body);
            (await install.KeysAsync()).ShouldBeEmpty();
        }

        await Refused(await install.CreateAsync(ada, "   ", code: "000000"), "name", "validation.required");
        await Refused(await install.CreateAsync(ada, new string('a', 101), code: "000000"), "name", "validation.too-long");
        await Refused(await install.CreateAsync(ada, "Line one\nline two", code: "000000"), "name", "integration-keys.name-line-break");
        await Refused(await install.CreateAsync(ada, "No permission", [], code: "000000"), "permissions", "integration-keys.permission-required");
        await Refused(await install.CreateAsync(ada, "Write", ["WritePositions"], code: "000000"), "permissions", "integration-keys.permission-unknown");
        await Refused(await install.CreateAsync(ada, "Twice", ["ReadPositions", "ReadPositions"], code: "000000"), "permissions", "integration-keys.permission-unknown");
        await Refused(await install.CreateAsync(ada, "Odd expiry", days: 45, code: "000000"), "expiresInDays", "integration-keys.expiry-unknown");
        await Refused(await install.CreateAsync(ada, "Not listed", days: 60, code: "000000"), "expiresInDays", "integration-keys.expiry-unknown");
        await Refused(await install.CreateAsync(ada, "Almost a year", days: 364, code: "000000"), "expiresInDays", "integration-keys.expiry-unknown");
        await Refused(await install.CreateAsync(ada, "Never", days: null, code: "000000"), "expiresInDays", "integration-keys.expiry-unknown");
        await Refused(await install.CreateAsync(ada, "No code", code: string.Empty), "code", "validation.required");

        // A name of 100 code points fits, emoji included (counted as the database counts).
        (await install.CreateAsync(ada, string.Concat(Enumerable.Repeat("😀", 100)))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AC1_a_wrong_code_is_refused_counts_on_the_sign_in_lock_and_the_fifth_locks_for_15_minutes()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        for (int attempt = 1; attempt <= 5; attempt++)
        {
            ApiResult wrong = await install.CreateAsync(ada, "Warehouse", code: "000000");
            (wrong.Status, wrong.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"), $"attempt {attempt}");
        }

        ApiResult locked = await install.CreateAsync(ada, "Warehouse");
        (locked.Status, locked.Code).ShouldBe((HttpStatusCode.Locked, "auth.locked"));
        (await install.Auth.SignInAsync("ada@acme.test")).Status.ShouldBe(HttpStatusCode.Locked, "the same lock as sign-in");
        (await install.KeysAsync()).ShouldBeEmpty();
        (await install.ChangeRecordsAsync()).ShouldBeEmpty();

        install.Clock.Advance(TimeSpan.FromMinutes(15));
        (await install.CreateAsync(await install.TokenAsync(), "Warehouse")).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AC1_a_code_is_accepted_once()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        string code = install.Code();

        (await install.CreateAsync(ada, "First", code: code)).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult again = await install.CreateAsync(ada, "Second", code: code);
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Unauthorized, "auth.invalid-code"));
        (await install.KeysAsync()).Select(k => k.Name).ShouldBe(["First"]);
    }

    [Fact]
    public async Task AC1_names_are_unique_among_active_keys_case_ignored_and_a_revoked_or_expired_key_s_name_is_free()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        (Guid first, _) = await install.KeyAsync("Warehouse", days: 30);

        ApiResult taken = await install.CreateAsync(ada, "  WAREHOUSE  ");
        (taken.Status, taken.Code).ShouldBe((HttpStatusCode.Conflict, "integration-keys.name-taken"));
        (await install.RevokeAsync(ada, first)).Status.ShouldBe(HttpStatusCode.OK);
        (Guid second, _) = await install.KeyAsync("warehouse", days: 30);
        (await install.KeysAsync()).Single(k => k.Id == second).Name.ShouldBe("warehouse");

        install.Clock.Advance(TimeSpan.FromDays(30));
        (await install.KeyAsync("Warehouse")).Id.ShouldNotBe(second);
    }

    [Fact]
    public async Task AC1_an_eleventh_active_key_is_refused_and_revoked_or_expired_keys_do_not_count()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        (Guid shortLived, _) = await install.KeyAsync("Key 0", days: 30);
        var ids = new List<Guid> { shortLived };
        for (int i = 1; i < 10; i++)
        {
            ids.Add((await install.KeyAsync($"Key {i}", days: 365)).Id);
        }

        ApiResult eleventh = await install.CreateAsync(ada, "Key 10");
        (eleventh.Status, eleventh.Code).ShouldBe((HttpStatusCode.Conflict, "integration-keys.limit"));
        (await install.KeysAsync()).Count.ShouldBe(10);

        (await install.RevokeAsync(ada, ids[5])).Status.ShouldBe(HttpStatusCode.OK);
        (await install.KeyAsync("Key 10")).Id.ShouldNotBe(Guid.Empty);
        (await install.CreateAsync(ada, "Key 11")).Code.ShouldBe("integration-keys.limit");

        install.Clock.Advance(TimeSpan.FromDays(30));
        (await install.KeyAsync("Key 11")).Id.ShouldNotBe(Guid.Empty);
        (await install.KeysAsync()).Count.ShouldBe(12);
    }

    [Fact]
    public async Task AC1_two_administrators_creating_the_tenth_and_eleventh_key_at_once_leave_ten()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        string ali = await install.TokenAsync("ali@acme.test");
        for (int i = 0; i < 9; i++)
        {
            await install.KeyAsync($"Key {i}");
        }

        string adaCode = install.Code();
        string aliCode = install.Code("ali@acme.test");
        ApiResult[] both = await Task.WhenAll(
            install.CreateAsync(ada, "Ada's tenth", code: adaCode),
            install.CreateAsync(ali, "Ali's tenth", code: aliCode, email: "ali@acme.test"));

        both.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        both.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("integration-keys.limit");
        (await install.KeysAsync()).Count.ShouldBe(10);
    }

    [Fact]
    public async Task AC2_revoke_shows_who_and_when_records_it_and_a_second_revoke_is_refused()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (Guid id, _) = await install.KeyAsync();
        install.Clock.Advance(TimeSpan.FromHours(1));
        string ali = await install.TokenAsync("ali@acme.test");
        DateTimeOffset at = install.Clock.GetUtcNow();

        ApiResult revoked = await install.RevokeAsync(ali, id);
        revoked.Status.ShouldBe(HttpStatusCode.OK, revoked.Body);
        revoked.CacheControl.ShouldBe("no-store");

        JsonElement item = Single(await install.ListAsync(ali), id);
        item.GetProperty("status").GetString().ShouldBe("Revoked");
        item.GetProperty("revokedByName").GetString().ShouldBe("Ali Admin");
        item.GetProperty("revokedAt").GetDateTimeOffset().ShouldBe(at);

        ApiResult again = await install.RevokeAsync(ali, id);
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "integration-keys.already-revoked"));
        List<IntegrationKeyChangeRecord> records = await install.ChangeRecordsAsync();
        records.Select(r => (r.Kind, r.ActorUserId, r.KeyId)).ShouldBe([(IntegrationKeyChangeKind.Created, install.Ada.Id, id), (IntegrationKeyChangeKind.Revoked, (await install.KeysAsync()).Single().RevokedByUserId!.Value, id)]);
        records[1].At.ShouldBe(at);
    }

    [Fact]
    public async Task AC2_an_expired_key_shows_expired_and_the_list_puts_active_keys_first()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        (Guid old, _) = await install.KeyAsync("Old", days: 30);
        install.Clock.Advance(TimeSpan.FromDays(29));
        (Guid revoked, _) = await install.KeyAsync("Revoked");
        (await install.RevokeAsync(await install.TokenAsync(), revoked)).Status.ShouldBe(HttpStatusCode.OK);
        (Guid active, _) = await install.KeyAsync("Active");
        install.Clock.Advance(TimeSpan.FromDays(1));

        ApiResult list = await install.ListAsync(await install.TokenAsync());
        list.Json.GetProperty("keys").EnumerateArray().Select(k => (k.GetProperty("id").GetGuid(), k.GetProperty("status").GetString()))
            .ShouldBe([(active, "Active"), (revoked, "Revoked"), (old, "Expired")]);
    }

    [Fact]
    public async Task AC2_every_other_role_is_refused_every_key_request_and_another_organization_s_key_is_not_found()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        (Guid id, _) = await install.KeyAsync();
        foreach (string email in IntegrationInstall.OtherRoles)
        {
            string token = await install.TokenAsync(email);
            foreach ((string name, ApiResult answer) in new[]
            {
                ("list", await install.ListAsync(token)),
                ("create", await install.CreateAsync(token, "Mine", code: "123456")),
                ("revoke", await install.RevokeAsync(token, id)),
            })
            {
                (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), $"{email} {name}");
                answer.Body.ShouldNotContain("Reporting warehouse");
            }
        }

        foreach (ApiResult answer in new[] { await install.ListAsync(null), await install.CreateAsync(null, code: "123456"), await install.RevokeAsync(null, id) })
        {
            answer.Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        string gul = await install.TokenAsync("gul@globex.test");
        (await install.RevokeAsync(gul, id)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await install.RevokeAsync(gul, Guid.CreateVersion7())).Status.ShouldBe(HttpStatusCode.NotFound);
        (await install.ListAsync(gul)).Json.GetProperty("keys").GetArrayLength().ShouldBe(0);
        (await install.KeysAsync()).Single().RevokedAt.ShouldBeNull();
        (await install.ChangeRecordsAsync()).Count.ShouldBe(1);
    }
}

/// <summary>
/// Spec 0023, AC-1 (Known traps, spec 0004 L-a: a race test can pass without the race): a create waits on the organization's
/// row lock, and once the holder has added the 10th active key and committed, the waiting create re-counts and is refused.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IntegrationKeyLockTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC1_a_create_waits_for_the_organization_lock_and_counts_what_the_holder_committed()
    {
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        for (int i = 0; i < 9; i++)
        {
            await install.KeyAsync($"Key {i}");
        }

        string code = install.Code();
        await using var holder = new Npgsql.NpgsqlConnection(install.ConnectionString);
        await holder.OpenAsync(IntegrationInstall.Ct);
        await using Npgsql.NpgsqlTransaction transaction = await holder.BeginTransactionAsync(IntegrationInstall.Ct);
        await using (var lockTenant = new Npgsql.NpgsqlCommand($"SELECT 1 FROM tenants WHERE id = '{install.AcmeId}' FOR UPDATE", holder, transaction))
        {
            await lockTenant.ExecuteNonQueryAsync(IntegrationInstall.Ct);
        }

        Task<ApiResult> waiting = install.CreateAsync(ada, "Waiting", code: code);
        (await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(2), IntegrationInstall.Ct))).ShouldNotBe(waiting, "the create waits on the organization's lock");
        (await TestIdentities.ReadAsync(
            TestIdentities.AdminOf(install.ConnectionString),
            "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock'")).Single().ShouldNotBe("0", "observed waiting");

        (IntegrationKey tenth, _) = IntegrationKeyPersistenceTests.NewKey(install.Ada, "Tenth");
        await using (var insert = new Npgsql.NpgsqlCommand(
            "INSERT INTO integration_keys (id, tenant_id, public_id, secret_hash, name, read_positions, read_applications, created_by_user_id, created_at, expires_at) "
            + $"VALUES ('{tenth.Id}', '{install.AcmeId}', '{tenth.PublicId}', decode('{Convert.ToHexString(tenth.SecretHash)}', 'hex'), 'Tenth', true, true, '{install.Ada.Id}', '{install.Clock.GetUtcNow():O}', '{install.Clock.GetUtcNow().AddDays(90):O}')",
            holder,
            transaction))
        {
            await insert.ExecuteNonQueryAsync(IntegrationInstall.Ct);
        }

        await transaction.CommitAsync(IntegrationInstall.Ct);
        ApiResult refused = await waiting;
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "integration-keys.limit"));
        (await install.KeysAsync()).Count.ShouldBe(10);
    }
}
