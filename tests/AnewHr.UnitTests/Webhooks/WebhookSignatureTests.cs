using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Integrations;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-4: <c>v1=</c> and the hex HMAC-SHA256 under the secret's text over <c>&lt;timestamp&gt;.&lt;body&gt;</c>.</summary>
public sealed class WebhookSignatureTests
{
    // A fixed vector, computed independently: HMAC-SHA256(key = the secret's text, message = "1765098000." + body).
    private const string Secret = "anhr_whsec_AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"; // gitleaks:allow fixed test vector (bytes 00…1f), not a credential
    private const string Body = """{"id":"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b","type":"application.created","version":1,"occurred_at":"2026-12-07T09:00:00Z","data":{"position_business_id":"POZ-2026-001","candidate_business_id":"A-0001","stage":"Screening"}}""";

    [Fact]
    public void AC4_the_signature_matches_a_fixed_vector()
    {
        WebhookSigningSecret secret = WebhookSigningSecret.FromText(Secret)!;
        string expected = "v1=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes("1765098000." + Body)));

        WebhookSignature.Compute(secret, 1_765_098_000, Encoding.UTF8.GetBytes(Body)).ShouldBe(expected);
        expected.ShouldBe("v1=" + Hex(Secret, "1765098000." + Body));
    }

    [Fact]
    public void AC4_another_timestamp_body_or_secret_gives_another_signature()
    {
        WebhookSigningSecret secret = WebhookSigningSecret.FromText(Secret)!;
        byte[] body = Encoding.UTF8.GetBytes(Body);
        string signature = WebhookSignature.Compute(secret, 1_765_098_000, body);

        signature.ShouldMatch("^v1=[0-9a-f]{64}$");
        WebhookSignature.Compute(secret, 1_765_098_001, body).ShouldNotBe(signature);
        WebhookSignature.Compute(secret, 1_765_098_000, Encoding.UTF8.GetBytes(Body.Replace("A-0001", "A-0002", StringComparison.Ordinal))).ShouldNotBe(signature);
        WebhookSignature.Compute(WebhookSigningSecret.Generate(), 1_765_098_000, body).ShouldNotBe(signature);
    }

    /// <summary>A second, plain implementation (byte by byte, RFC 2104) to check the product's against.</summary>
    private static string Hex(string key, string message)
    {
        byte[] k = Encoding.UTF8.GetBytes(key);
        byte[] padded = new byte[64];
        k.CopyTo(padded, 0);
        byte[] inner = [.. padded.Select(b => (byte)(b ^ 0x36)), .. Encoding.UTF8.GetBytes(message)];
        byte[] outer = [.. padded.Select(b => (byte)(b ^ 0x5c)), .. SHA256.HashData(inner)];
        return Convert.ToHexStringLower(SHA256.HashData(outer));
    }

    /// <summary>
    /// The integrator reference's example (docs/integration-api.md, Webhooks) is one the product issues and signs: its
    /// secret parses, and the product's signature of its body at its timestamp is the header it shows.
    /// </summary>
    [Fact]
    public void AC4_the_integrator_reference_example_secret_parses_and_its_signature_is_the_products()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "AnewHr.slnx")))
        {
            directory = Path.GetDirectoryName(directory) ?? throw new InvalidOperationException("The repository root was not found.");
        }

        string reference = File.ReadAllText(Path.Combine(directory, "docs", "integration-api.md"));
        string[] secrets = [.. System.Text.RegularExpressions.Regex.Matches(reference, "anhr_whsec_[A-Za-z0-9_-]{43}").Select(m => m.Value).Distinct()];
        WebhookSigningSecret secret = WebhookSigningSecret.FromText(secrets.ShouldHaveSingleItem()).ShouldNotBeNull("the example secret is canonical");
        string body = System.Text.RegularExpressions.Regex.Match(reference, @"\n(\{""id"":[^\n]+\})\n").Groups[1].Value;
        string header = System.Text.RegularExpressions.Regex.Match(reference, "Anew-Webhook-Signature: (v1=[0-9a-f]{64})").Groups[1].Value;
        long timestamp = long.Parse(System.Text.RegularExpressions.Regex.Match(reference, @"timestamp `(\d+)`").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        body.ShouldNotBeEmpty();
        WebhookSignature.Compute(secret, timestamp, Encoding.UTF8.GetBytes(body)).ShouldBe(header);
    }
}
