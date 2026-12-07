using System.Net;
using System.Text.Json;
using AnewHr.Application.Common.Security;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Integration;

/// <summary>
/// Spec 0023, AC-9: with every log category at Trace, across creating a key, a successful call, each 401 case of AC-5
/// (the query-string one included) and a revoke, no log line, problem answer, change record or call record holds the
/// key text or its secret part.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IntegrationKeySecrecyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC9_no_log_line_answer_or_record_holds_a_key_or_its_secret()
    {
        var logs = new CapturingLoggerProvider();
        await using IntegrationInstall install = await IntegrationInstall.CreateAsync(postgres.NewInstallation(), logs);
        string token = await install.TokenAsync();
        ApiResult created = await install.CreateAsync(token, code: install.Code());
        created.Status.ShouldBe(HttpStatusCode.OK, created.Body);
        string key = created.Json.GetProperty("key").GetString()!;
        Guid id = created.Json.GetProperty("id").GetGuid();
        IntegrationKeyText.TryParse(key, out IntegrationKeyText? parsed).ShouldBeTrue();
        string secret = key[^IntegrationKeyText.SecretLength..];
        string wrongSecret = key[..^IntegrationKeyText.SecretLength] + IntegrationKeyText.Generate().Reveal()[^IntegrationKeyText.SecretLength..];
        string unknown = IntegrationKeyText.Generate().Reveal();

        var answers = new List<RawAnswer>
        {
            await install.KeyCallAsync("positions", key),
            await install.CallAsync("positions", null),
            await install.CallAsync("positions", $"Bearer {key}x"),
            await install.KeyCallAsync("positions", unknown),
            await install.KeyCallAsync("positions", wrongSecret),
            await install.CallAsync($"positions?key={key}&k={Uri.EscapeDataString(key)}", null),
            await install.CallAsync($"/api/v1/positions?access_token={key}", null),
            await install.KeyCallAsync("/api/v1/positions", key),
        };
        answers[0].Status.ShouldBe(HttpStatusCode.OK, answers[0].Body);

        // Fix round 1 (review L-2 = VERIFY F-1): a double-encoded marker, the key without its marker, and the key in a
        // path segment of an integration route (404, which MVC logs at Trace with the action's arguments).
        string bare = key[IntegrationKeyText.Marker.Length..];
        string doubleEncoded = "%2561nhr%255F" + Uri.EscapeDataString(bare).Replace("_", "%255F", StringComparison.Ordinal);
        RawAnswer[] addressed =
        [
            await install.KeyCallAsync($"positions?k=%2561nhr_{bare}", key),
            await install.KeyCallAsync($"positions?pageSize=5&after={doubleEncoded}", key),
            await install.KeyCallAsync($"positions?token={bare}", key),
            await install.KeyCallAsync($"/api/v1/positions?token={bare}", key),
            await install.KeyCallAsync($"positions/{key}/applications", key),
            await install.KeyCallAsync($"positions/{bare}/applications", key),
            await install.KeyCallAsync($"positions/%2561nhr_{bare}/applications", key),
            await install.CallAsync($"positions/{key}/applications?pageSize={bare}&after={key}", null),
        ];
        addressed[0].Status.ShouldBe(HttpStatusCode.OK, addressed[0].Body);
        addressed[1].Status.ShouldBe(HttpStatusCode.OK, addressed[1].Body);
        addressed[2].Status.ShouldBe(HttpStatusCode.OK, addressed[2].Body);
        addressed[4].Status.ShouldBe(HttpStatusCode.NotFound, addressed[4].Body);
        addressed[5].Status.ShouldBe(HttpStatusCode.NotFound, addressed[5].Body);
        addressed[6].Status.ShouldBe(HttpStatusCode.NotFound, addressed[6].Body);
        addressed[7].Status.ShouldBe(HttpStatusCode.Unauthorized, addressed[7].Body);

        (await install.RevokeAsync(await install.TokenAsync(), id)).Status.ShouldBe(HttpStatusCode.OK);
        answers.Add(await install.KeyCallAsync("positions", key));
        install.Clock.Advance(TimeSpan.FromDays(100));
        answers.Add(await install.KeyCallAsync("positions", key));
        answers.Skip(1).ShouldAllBe(a => a.Status == HttpStatusCode.Unauthorized);
        answers.AddRange(addressed);

        string[] forbidden = [key, secret, wrongSecret[^IntegrationKeyText.SecretLength..], unknown, Uri.EscapeDataString(key), $"{parsed!.PublicId}_{secret}", Uri.EscapeDataString(secret), secret[..20], secret[^20..]];
        string[] lines = [.. logs.Lines];
        lines.ShouldNotBeEmpty();
        lines.ShouldContain(l => l.Contains("/api/integration/v1/positions", StringComparison.Ordinal), "the requests were logged at Trace");
        lines.ShouldContain(l => l.Contains("Executing action method", StringComparison.Ordinal), "MVC logged its actions at Trace");
        lines.ShouldContain(l => l.Contains("/api/integration/v1/positions/redacted/applications", StringComparison.Ordinal), "the key in the path was logged redacted");
        foreach (string text in forbidden)
        {
            lines.ShouldNotContain(l => l.Contains(text, StringComparison.Ordinal), "a log line");
            answers.ShouldNotContain(a => a.Body.Contains(text, StringComparison.Ordinal) || a.Headers.Values.Any(v => v.Contains(text, StringComparison.Ordinal)), "an answer");
            (await install.ChangeRecordsAsync()).ShouldNotContain(r => JsonSerializer.Serialize(r, (JsonSerializerOptions?)null).Contains(text, StringComparison.Ordinal), "a change record");
            (await install.CallRecordsAsync()).ShouldNotContain(r => JsonSerializer.Serialize(r, (JsonSerializerOptions?)null).Contains(text, StringComparison.Ordinal), "a call record");
            (await install.KeysAsync()).ShouldNotContain(k => JsonSerializer.Serialize(k, (JsonSerializerOptions?)null).Contains(text, StringComparison.Ordinal), "the stored key");
        }

        lines.ShouldNotContain(l => l.Contains("anhr_", StringComparison.OrdinalIgnoreCase) && !l.Contains(parsed.PublicId, StringComparison.Ordinal) && l.Contains("Request starting", StringComparison.Ordinal), "no key in a logged address");
    }
}
