using System.Security.Cryptography;
using AnewHr.Application.Common.Integrations;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.CandidateCvs;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>Spec 0024, AC-1 and AC-9: the secret's shape, and its sealing bound to organization and endpoint.</summary>
public sealed class AesGcmWebhookSecretSealerTests
{
    private static readonly byte[] SecretKey = RandomNumberGenerator.GetBytes(32);
    private readonly AesGcmWebhookSecretSealer _sealer = new(AesGcmCvSealerTests.Settings(SecretKey));
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Endpoint = Guid.CreateVersion7();

    [Fact]
    public void AC1_a_secret_is_the_marker_and_256_random_bits_and_never_printed()
    {
        WebhookSigningSecret secret = WebhookSigningSecret.Generate();
        WebhookSigningSecret other = WebhookSigningSecret.Generate();

        secret.Reveal().ShouldMatch("^anhr_whsec_[A-Za-z0-9_-]{43}$");
        System.Buffers.Text.Base64Url.DecodeFromChars(secret.Reveal().AsSpan(11)).Length.ShouldBe(32);
        secret.Reveal().ShouldNotBe(other.Reveal());
        secret.ToString().ShouldBe("[secret]");
        $"{secret}".ShouldNotContain("anhr_whsec_");
        WebhookSigningSecret.FromText(secret.Reveal())!.Reveal().ShouldBe(secret.Reveal());
        WebhookSigningSecret.FromText(secret.Reveal()[..^1]).ShouldBeNull();
        WebhookSigningSecret.FromText("anhr_whsx_" + secret.Reveal()[10..]).ShouldBeNull();
    }

    [Fact]
    public void AC1_the_sealed_value_opens_for_its_organization_and_endpoint_and_holds_no_text_of_the_secret()
    {
        WebhookSigningSecret secret = WebhookSigningSecret.Generate();

        string sealedSecret = _sealer.Seal(secret, Tenant, Endpoint);

        sealedSecret.ShouldStartWith("w1.");
        sealedSecret.ShouldNotContain(secret.Reveal());
        sealedSecret.ShouldNotContain(secret.Reveal()[11..]);
        sealedSecret.ShouldNotContain(secret.Reveal()[11..31]);
        _sealer.Unseal(sealedSecret, Tenant, Endpoint)!.Reveal().ShouldBe(secret.Reveal());
        _sealer.Seal(secret, Tenant, Endpoint).ShouldNotBe(sealedSecret, "a fresh nonce each time");
    }

    [Fact]
    public void AC1_a_sealed_value_copied_to_another_endpoint_or_organization_does_not_open()
    {
        string sealedSecret = _sealer.Seal(WebhookSigningSecret.Generate(), Tenant, Endpoint);

        _sealer.Unseal(sealedSecret, Tenant, Guid.CreateVersion7()).ShouldBeNull();
        _sealer.Unseal(sealedSecret, Guid.CreateVersion7(), Endpoint).ShouldBeNull();
        _sealer.Unseal(sealedSecret, Endpoint, Tenant).ShouldBeNull("the two ids are not interchangeable");
    }

    [Fact]
    public void AC1_an_altered_value_or_another_installation_key_does_not_open()
    {
        string sealedSecret = _sealer.Seal(WebhookSigningSecret.Generate(), Tenant, Endpoint);
        byte[] box = Convert.FromBase64String(sealedSecret[3..]);
        box[^1] ^= 1;

        _sealer.Unseal("w1." + Convert.ToBase64String(box), Tenant, Endpoint).ShouldBeNull();
        _sealer.Unseal("k1." + sealedSecret[3..], Tenant, Endpoint).ShouldBeNull();
        _sealer.Unseal("w1.not base64", Tenant, Endpoint).ShouldBeNull();
        _sealer.Unseal(string.Empty, Tenant, Endpoint).ShouldBeNull();
        new AesGcmWebhookSecretSealer(AesGcmCvSealerTests.Settings(RandomNumberGenerator.GetBytes(32))).Unseal(sealedSecret, Tenant, Endpoint).ShouldBeNull();
    }

    [Fact]
    public void AC1_the_subkey_is_its_own_not_the_provider_keys()
    {
        AesGcmWebhookSecretSealer.SubkeyInfo.ShouldBe("webhook-signing-secrets");
        AesGcmWebhookSecretSealer.SubkeyInfo.ShouldNotBe(AesGcmProviderKeyProtector.SubkeyInfo);
    }
}
