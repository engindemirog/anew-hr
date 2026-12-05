using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>
/// Spec 0013, AC-3 (S7): the key is in no answer (decoded, Known traps: escaping), no log line at any level (MVC Trace
/// included), and no stored column in readable form; a stored value copied to another organization is a rejected key.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EngineProviderSecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static string Decoded(ApiResult answer) =>
        answer.Body.Length == 0 ? string.Empty : JsonSerializer.Serialize(JsonDocument.Parse(answer.Body).RootElement, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    [Fact]
    public async Task AC3_no_answer_log_line_or_stored_column_holds_the_key_and_logs_hold_not_even_its_last_four()
    {
        var logs = new CapturingLoggerProvider();
        // The real adapter, over the refusing network: the SDK's own path runs and logs what it would.
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation(), logs, realAdapter: true);
        string ada = await install.TokenAsync();

        List<ApiResult> answers = [];
        answers.Add(await install.SaveAsync(ada, EngineInstall.KeyA));
        answers.Add(await install.SaveAsync(ada, EngineInstall.KeyB));
        uint version = await install.VersionAsync(ada);
        answers.Add(await install.TestAsync(ada, version));
        answers.Add(await install.ReplaceKeyAsync(ada, EngineInstall.KeyB, await install.VersionAsync(ada)));
        answers.Add(await install.ReplaceKeyAsync(ada, "test-key-has a space-0000", await install.VersionAsync(ada)));
        answers.Add(await install.ReplaceKeyAsync(ada, EngineInstall.KeyA, version));
        answers.Add(await install.GetAsync(ada));
        answers.Add(await install.TestAsync(ada, await install.VersionAsync(ada)));

        answers[2].Json.GetProperty("outcome").GetString().ShouldBe("Unreachable", "the refusing network: no test reaches a provider");
        install.Network.Refused.ShouldBeGreaterThan(0);
        foreach (ApiResult answer in answers)
        {
            foreach (string text in new[] { answer.Body, Decoded(answer) })
            {
                text.ShouldNotContain(EngineInstall.KeyA);
                text.ShouldNotContain(EngineInstall.KeyB);
                text.ShouldNotContain("has a space");
                text.ShouldNotContain("test-key");
            }
        }

        string[] lines = [.. logs.Lines];
        lines.ShouldNotBeEmpty();
        lines.ShouldContain(l => l.Contains("Trace", StringComparison.Ordinal), "the capture sees Trace");
        foreach (string secret in new[] { EngineInstall.KeyA, EngineInstall.KeyB, "test-key", "has a space", "7Qx2", "9zZ1" })
        {
            lines.Where(l => l.Contains(secret, StringComparison.Ordinal)).ShouldBeEmpty(secret);
        }

        EngineProviderSetup stored = (await install.SetupsAsync()).ShouldHaveSingleItem();
        stored.ProtectedKey.ShouldStartWith("k1.");
        string row = await TestTenants.QueryAsync(install.Factory, c => c.Database
            .SqlQueryRaw<string>("SELECT row_to_json(s)::text AS \"Value\" FROM engine_provider_setups s").SingleAsync(EngineInstall.Ct));
        row.ShouldNotContain("test-key");
        string audit = await TestTenants.QueryAsync(install.Factory, c => c.Database
            .SqlQueryRaw<string>("SELECT coalesce(string_agg(row_to_json(d)::text, ''), '') AS \"Value\" FROM audit_engine_details d").SingleAsync(EngineInstall.Ct));
        foreach (string secret in new[] { "test-key", "7Qx2", "9zZ1", stored.ProtectedKey })
        {
            audit.ShouldNotContain(secret);
        }
    }

    /// <summary>A provider's 401 that echoes the key it was sent, as some providers' error bodies do.</summary>
    private static HttpResponseMessage Unauthorized(HttpRequestMessage request) =>
        new(HttpStatusCode.Unauthorized)
        {
            RequestMessage = request,
            Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    type = "error",
                    error = new { type = "authentication_error", message = $"invalid x-api-key: {request.Headers.Authorization?.Parameter}" },
                    request_id = "req_offline_401",
                }),
                System.Text.Encoding.UTF8,
                "application/json"),
        };

    [Fact]
    public async Task AC3_a_provider_401_echoing_the_key_leaves_it_in_no_answer_log_line_or_audit_row()
    {
        // Review L-6: the real adapter and SDK over an offline provider that answers 401 authentication_error, its
        // body echoing the key, for the connection test and for an engine call through the gateway.
        var logs = new CapturingLoggerProvider();
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation(), logs, realAdapter: true);
        install.Network.Answer = Unauthorized;
        string ada = await install.TokenAsync();
        List<ApiResult> answers = [await install.SaveAsync(ada, EngineInstall.KeyA)];
        answers[0].Status.ShouldBe(HttpStatusCode.OK, answers[0].Body);
        Guid adaId = (await install.EntriesAsync())[0].Entry.ActorUserId;

        answers.Add(await install.TestAsync(ada, await install.VersionAsync(ada)));
        EngineResult<EngineIsolationTests.ProbeAnswer> called = await EngineIsolationTests.RunAsAsync(install, adaId, install.AcmeId);
        answers.Add(await install.GetAsync(ada));

        answers[1].Json.GetProperty("outcome").GetString().ShouldBe("KeyRejected");
        called.Unavailable.ShouldBe(EngineUnavailableReason.KeyRejected);
        install.Network.Refused.ShouldBe(0);
        // The key did travel, so each 401 body really echoed it.
        string.Join(" ; ", install.Network.Answered).ShouldBe($"GET /v1/models/claude-opus-5-5 | Bearer {EngineInstall.KeyA} ; POST /v1/messages | Bearer {EngineInstall.KeyA}");
        foreach (ApiResult answer in answers)
        {
            foreach (string text in new[] { answer.Body, Decoded(answer) })
            {
                text.ShouldNotContain(EngineInstall.KeyA);
                text.ShouldNotContain("test-key");
                text.ShouldNotContain("invalid x-api-key");
            }
        }

        string[] lines = [.. logs.Lines];
        lines.ShouldContain(l => l.Contains("Trace", StringComparison.Ordinal), "the capture sees Trace");
        foreach (string secret in new[] { EngineInstall.KeyA, "test-key", "7Qx2", "invalid x-api-key", "authentication_error", "req_offline_401" })
        {
            lines.Where(l => l.Contains(secret, StringComparison.Ordinal)).ShouldBeEmpty(secret);
        }

        string audit = await TestTenants.QueryAsync(install.Factory, c => c.Database
            .SqlQueryRaw<string>("SELECT coalesce(string_agg(row_to_json(d)::text, ''), '') AS \"Value\" FROM audit_engine_details d").SingleAsync(EngineInstall.Ct));
        audit.ShouldContain("KeyRejected");
        foreach (string secret in new[] { "test-key", "7Qx2", "invalid x-api-key", "req_offline_401" })
        {
            audit.ShouldNotContain(secret);
        }
    }

    [Fact]
    public async Task AC3_a_stored_key_copied_to_another_organization_is_rejected_without_reaching_the_provider()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());
        string ada = await install.TokenAsync();
        await install.SavedAsync(ada);
        EngineProviderSetup acme = (await install.SetupsAsync()).Single();
        await TestTenants.QueryAsync(install.Factory, c =>
        {
            c.EngineProviderSetups.Add(EngineProviderSetup.Create(install.Globex.Id, EngineProvider.Anthropic, acme.Model, acme.ProtectedKey, acme.KeyLastFour, install.Clock.GetUtcNow(), install.GlobexAdmin.Id));
            return c.SaveChangesAsync(EngineInstall.Ct);
        });
        string gul = await install.TokenAsync("gul@globex.test");

        ApiResult tested = await install.TestAsync(gul, await install.VersionAsync(gul));

        tested.Status.ShouldBe(HttpStatusCode.OK, tested.Body);
        tested.Json.GetProperty("outcome").GetString().ShouldBe("KeyRejected");
        install.Provider.Tests.ShouldBe(0);
        install.Provider.KeysSeen.ShouldBeEmpty();
    }
}
