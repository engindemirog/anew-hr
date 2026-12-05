using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>Spec 0013, AC-1, AC-2, AC-4 through the API on PostgreSQL, with the fake provider (AC-9).</summary>
[Trait("Category", "Integration")]
public sealed class EngineProviderEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC1_an_administrator_sets_up_changes_replaces_tests_and_removes_the_provider()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        ApiResult empty = await install.GetAsync(ada);
        (empty.Status, empty.CacheControl).ShouldBe((HttpStatusCode.OK, "no-store"));
        empty.Json.GetProperty("configured").GetBoolean().ShouldBeFalse();
        JsonElement choice = empty.Json.GetProperty("choices").EnumerateArray().ShouldHaveSingleItem();
        (choice.GetProperty("provider").GetString(), choice.GetProperty("defaultModel").GetString()).ShouldBe(("Anthropic", "claude-opus-5-5"));
        choice.GetProperty("models").EnumerateArray().Select(m => m.GetString()).ShouldBe(["claude-opus-5-5", "claude-sonnet-5-5"]);

        ApiResult saved = await install.SaveAsync(ada, "  " + EngineInstall.KeyA + " ");
        (saved.Status, saved.CacheControl).ShouldBe((HttpStatusCode.OK, "no-store"), saved.Body);
        JsonElement setup = saved.Json.GetProperty("setup");
        (setup.GetProperty("model").GetString(), setup.GetProperty("keyLastFour").GetString()).ShouldBe(("claude-opus-5-5", "7Qx2"));
        setup.GetProperty("lastTestOutcome").ValueKind.ShouldBe(JsonValueKind.Null);

        ApiResult tested = await install.TestAsync(ada, setup.GetProperty("version").GetUInt32());
        tested.Status.ShouldBe(HttpStatusCode.OK, tested.Body);
        (tested.Json.GetProperty("outcome").GetString(), tested.Json.GetProperty("kept").GetBoolean()).ShouldBe(("Connected", true));
        JsonElement afterTest = (await install.GetAsync(ada)).Json.GetProperty("setup");
        afterTest.GetProperty("lastTestOutcome").GetString().ShouldBe("Connected");
        afterTest.GetProperty("lastTestedAt").GetDateTimeOffset().ShouldBe(install.Clock.GetUtcNow());

        ApiResult changed = await install.ChangeModelAsync(ada, "claude-sonnet-5-5", afterTest.GetProperty("version").GetUInt32());
        changed.Status.ShouldBe(HttpStatusCode.OK, changed.Body);
        JsonElement afterChange = changed.Json.GetProperty("setup");
        (afterChange.GetProperty("model").GetString(), afterChange.GetProperty("keyLastFour").GetString()).ShouldBe(("claude-sonnet-5-5", "7Qx2"));
        afterChange.GetProperty("lastTestOutcome").ValueKind.ShouldBe(JsonValueKind.Null, "a changed model is not tested");

        ApiResult replaced = await install.ReplaceKeyAsync(ada, EngineInstall.KeyB, afterChange.GetProperty("version").GetUInt32());
        replaced.Status.ShouldBe(HttpStatusCode.OK, replaced.Body);
        replaced.Json.GetProperty("setup").GetProperty("keyLastFour").GetString().ShouldBe("9zZ1");

        ApiResult removed = await install.RemoveAsync(ada, replaced.Json.GetProperty("setup").GetProperty("version").GetUInt32());
        removed.Status.ShouldBe(HttpStatusCode.OK, removed.Body);
        removed.Json.GetProperty("configured").GetBoolean().ShouldBeFalse();
        (await install.SetupsAsync()).ShouldBeEmpty();

        (await install.EntriesAsync()).Select(e => e.Entry.Action).ShouldBe(
            [AuditAction.EngineProviderSaved, AuditAction.EngineCalled, AuditAction.EngineModelChanged, AuditAction.EngineKeyReplaced, AuditAction.EngineProviderRemoved]);
    }

    [Fact]
    public async Task AC1_the_answered_change_time_is_the_time_a_read_gives_back()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        install.Clock.Advance(TimeSpan.FromTicks(1_234_567)); // 0.1234567 s: PostgreSQL keeps 0.123456

        async Task<JsonElement> ShouldMatchTheReadAsync(ApiResult answer)
        {
            answer.Status.ShouldBe(HttpStatusCode.OK, answer.Body);
            JsonElement answered = answer.Json.GetProperty("setup");
            JsonElement read = (await install.GetAsync(ada)).Json.GetProperty("setup");
            answered.GetProperty("updatedAt").GetDateTimeOffset().ShouldBe(read.GetProperty("updatedAt").GetDateTimeOffset(), "VERIFY round 2, Info-2");
            read.GetProperty("updatedAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(install.Clock.GetUtcNow().UtcTicks - 7, TimeSpan.Zero));
            return read;
        }

        JsonElement saved = await ShouldMatchTheReadAsync(await install.SaveAsync(ada, EngineInstall.KeyA));
        install.Clock.Advance(TimeSpan.FromSeconds(1));
        JsonElement changed = await ShouldMatchTheReadAsync(await install.ChangeModelAsync(ada, "claude-sonnet-5-5", saved.GetProperty("version").GetUInt32()));
        install.Clock.Advance(TimeSpan.FromSeconds(1));
        await ShouldMatchTheReadAsync(await install.ReplaceKeyAsync(ada, EngineInstall.KeyB, changed.GetProperty("version").GetUInt32()));
    }

    [Fact]
    public async Task AC1_a_second_save_and_every_change_from_an_outdated_version_are_refused_and_change_nothing()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        uint outdated = await install.SavedAsync(ada);
        (await install.ChangeModelAsync(ada, "claude-sonnet-5-5", outdated)).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult again = await install.SaveAsync(ada, EngineInstall.KeyB);
        (again.Status, again.Code, again.CacheControl).ShouldBe((HttpStatusCode.Conflict, "engine-provider.exists", "no-store"));
        foreach (ApiResult stale in new[]
        {
            await install.ChangeModelAsync(ada, "claude-opus-5-5", outdated),
            await install.ReplaceKeyAsync(ada, EngineInstall.KeyB, outdated),
            await install.RemoveAsync(ada, outdated),
            await install.RemoveAsync(ada, null),
            await install.TestAsync(ada, outdated),
        })
        {
            (stale.Status, stale.Code).ShouldBe((HttpStatusCode.Conflict, "engine-provider.changed"), stale.Body);
        }

        EngineProviderSetup stored = (await install.SetupsAsync()).ShouldHaveSingleItem();
        (stored.Model, stored.KeyLastFour).ShouldBe(("claude-sonnet-5-5", "7Qx2"));
        (await install.EntriesAsync()).Count.ShouldBe(2, "refusals append nothing");
        install.Provider.Tests.ShouldBe(0);
    }

    public static TheoryData<string, string, string> RefusedKeys => new()
    {
        { "19 characters", "test-key-0123456789"[..19], "engine-provider.key-too-short" },
        { "301 characters", "test-key-" + new string('x', 292), "engine-provider.key-too-long" },
        { "a space", "test-key-0123 456789-abcd", "engine-provider.key-invalid-characters" },
        { "a tab", "test-key-0123\t456789-abcd", "engine-provider.key-invalid-characters" },
        { "empty", "", "validation.required" },
    };

    [Theory]
    [MemberData(nameof(RefusedKeys))]
    public async Task AC2_a_refused_key_is_named_at_its_field_never_echoed_and_nothing_is_stored(string kind, string key, string code)
    {
        _ = kind;
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        ApiResult refused = await install.SaveAsync(ada, key);

        refused.Status.ShouldBe(HttpStatusCode.BadRequest, refused.Body);
        refused.Json.GetProperty("errors").GetProperty("apiKey").EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
        if (key.Length > 0)
        {
            // Decoded (Known traps: escaping): neither the key nor its prefix; not a random digit run, which a
            // trace id can hold by chance (the first build of this test was flaky on "0123").
            string decoded = JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(refused.Body), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            foreach (string text in new[] { refused.Body, decoded })
            {
                text.ShouldNotContain(key.Trim(), Case.Sensitive);
                text.ShouldNotContain("test-key", Case.Sensitive);
            }
        }

        (await install.SetupsAsync()).ShouldBeEmpty();
        (await install.EntriesAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("OpenAI", "claude-opus-5-5", "provider", "engine-provider.provider-unknown")]
    [InlineData("Anthropic", "claude-haiku-5-5", "model", "engine-provider.model-unknown")]
    public async Task AC2_an_unknown_provider_or_model_is_refused_at_its_field(string provider, string model, string field, string code)
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        ApiResult refused = await install.SaveAsync(ada, EngineInstall.KeyA, model, provider);

        refused.Status.ShouldBe(HttpStatusCode.BadRequest, refused.Body);
        refused.Json.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()).ShouldBe([code]);
        (await install.SetupsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ConnectionTestOutcome.Connected)]
    [InlineData(ConnectionTestOutcome.KeyRejected)]
    [InlineData(ConnectionTestOutcome.ModelNotAvailable)]
    [InlineData(ConnectionTestOutcome.Unreachable)]
    [InlineData(ConnectionTestOutcome.RateLimited)]
    public async Task AC4_each_test_outcome_is_answered_kept_with_its_time_and_recorded(ConnectionTestOutcome outcome)
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        uint version = await install.SavedAsync(ada);
        install.Provider.Outcome = outcome;

        ApiResult tested = await install.TestAsync(ada, version);

        tested.Status.ShouldBe(HttpStatusCode.OK, tested.Body);
        tested.Json.GetProperty("outcome").GetString().ShouldBe(outcome.ToString());
        EngineProviderSetup stored = (await install.SetupsAsync()).ShouldHaveSingleItem();
        (stored.LastTestOutcome, stored.LastTestedAt).ShouldBe((outcome, install.Clock.GetUtcNow()));
        AuditEngineDetail detail = (await install.EntriesAsync())[^1].Detail;
        (detail.Purpose, detail.Attempts).ShouldBe(((EnginePurpose?)EnginePurpose.ConnectionTest, (short?)1));
    }

    [Fact]
    public async Task AC4_a_test_without_a_set_up_is_refused()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();

        ApiResult refused = await install.TestAsync(ada, 1);

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "engine-provider.not-configured"));
        install.Provider.Tests.ShouldBe(0);
    }

    [Fact]
    public async Task AC4_a_test_whose_key_was_replaced_meanwhile_is_answered_but_not_kept_on_PostgreSQL()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        uint version = await install.SavedAsync(ada);
        install.Provider.DuringTest = async () =>
            (await install.ReplaceKeyAsync(ada, EngineInstall.KeyB, version)).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult tested = await install.TestAsync(ada, version);

        tested.Status.ShouldBe(HttpStatusCode.OK, tested.Body);
        tested.Json.GetProperty("kept").GetBoolean().ShouldBeFalse();
        EngineProviderSetup stored = (await install.SetupsAsync()).ShouldHaveSingleItem();
        (stored.KeyLastFour, stored.LastTestOutcome).ShouldBe(("9zZ1", null));
    }
}
