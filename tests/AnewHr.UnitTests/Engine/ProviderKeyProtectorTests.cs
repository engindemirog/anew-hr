using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Engine;
using AnewHr.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-3 (S7, ADR-0004): a stored provider key is ciphertext under an HKDF subkey, bound to its organization.</summary>
public sealed class ProviderKeyProtectorTests
{
    private static readonly byte[] InstallationKey = RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes);
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    private static AuthSettings Settings(byte[] secretKey) => AuthSettings.From(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
            [AuthSettings.SecretKeyKey] = Convert.ToBase64String(secretKey),
        })
        .Build());

    private readonly AesGcmProviderKeyProtector _protector = new(Settings(InstallationKey));

    private static ProviderApiKey Key => ProviderApiKey.FromEntered(EngineTestBed.KeyA);

    [Fact]
    public void AC3_the_key_round_trips_for_its_own_organization()
    {
        string stored = _protector.Protect(Key, TenantA);

        _protector.Unprotect(stored, TenantA)!.Reveal().ShouldBe(EngineTestBed.KeyA);
    }

    [Fact]
    public void AC3_the_stored_value_is_k1_prefixed_ciphertext_holding_neither_the_key_nor_its_last_four()
    {
        string stored = _protector.Protect(Key, TenantA);

        stored.ShouldStartWith("k1.");
        stored.ShouldNotContain(EngineTestBed.KeyA);
        stored.ShouldNotContain("7Qx2");
        Encoding.UTF8.GetString(Convert.FromBase64String(stored[3..])).ShouldNotContain("test-key");
        _protector.Protect(Key, TenantA).ShouldNotBe(stored, "a fresh nonce every time");
    }

    [Fact]
    public void AC3_a_value_copied_to_another_organization_altered_or_foreign_does_not_decrypt()
    {
        string stored = _protector.Protect(Key, TenantA);
        byte[] box = Convert.FromBase64String(stored[3..]);
        box[^1] ^= 1;

        _protector.Unprotect(stored, TenantB).ShouldBeNull();
        _protector.Unprotect("k1." + Convert.ToBase64String(box), TenantA).ShouldBeNull();
        _protector.Unprotect("k2." + stored[3..], TenantA).ShouldBeNull();
        _protector.Unprotect("k1.not base64!", TenantA).ShouldBeNull();
        _protector.Unprotect("k1.AAAA", TenantA).ShouldBeNull();
    }

    [Fact]
    public void ADR0004_the_subkey_is_not_the_installation_key_itself_nor_the_second_factor_key()
    {
        string stored = _protector.Protect(Key, TenantA);
        byte[] box = Convert.FromBase64String(stored[3..]);
        byte[] plain = new byte[box.Length - 28];
        using var aes = new AesGcm(InstallationKey, 16);

        Should.Throw<CryptographicException>(() => aes.Decrypt(box.AsSpan(0, 12), box.AsSpan(12, plain.Length), box.AsSpan(12 + plain.Length), plain, TenantA.ToByteArray()));
        new AesGcmProviderKeyProtector(Settings(RandomNumberGenerator.GetBytes(32))).Unprotect(stored, TenantA).ShouldBeNull("another installation's key");
    }
}
