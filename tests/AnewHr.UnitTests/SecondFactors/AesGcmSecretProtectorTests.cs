using System.Security.Cryptography;
using System.Text;
using AnewHr.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-8: the stored secret is ciphertext, bound to its user, and tampering is refused.</summary>
public sealed class AesGcmSecretProtectorTests
{
    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly Guid UserId = Guid.NewGuid();

    private static AuthSettings Settings(string? secretKey = null) => AuthSettings.From(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
            [AuthSettings.SecretKeyKey] = secretKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)),
        })
        .Build());

    private readonly AesGcmSecretProtector _protector = new(Settings());

    [Fact]
    public void Protected_secret_round_trips_for_its_user()
    {
        string stored = _protector.Protect(Secret, UserId);

        _protector.Unprotect(stored, UserId).ShouldBe(Secret);
    }

    [Fact]
    public void Stored_form_holds_neither_the_secret_nor_its_app_key()
    {
        string stored = _protector.Protect(Secret, UserId);

        stored.ShouldStartWith("k1.");
        stored.ShouldNotContain(Convert.ToBase64String(Secret));
        stored.ShouldNotContain(new Rfc6238Totp().KeyOf(Secret));
        Convert.FromBase64String(stored[3..]).AsSpan().IndexOf(Secret).ShouldBe(-1);
    }

    [Fact]
    public void Same_secret_is_stored_differently_each_time() =>
        _protector.Protect(Secret, UserId).ShouldNotBe(_protector.Protect(Secret, UserId));

    [Fact]
    public void Altered_ciphertext_is_refused()
    {
        string stored = _protector.Protect(Secret, UserId);
        byte[] sealedBox = Convert.FromBase64String(stored[3..]);
        sealedBox[15] ^= 0x01;

        Should.Throw<CryptographicException>(() => _protector.Unprotect("k1." + Convert.ToBase64String(sealedBox), UserId));
    }

    [Fact]
    public void Secret_copied_to_another_user_is_refused() =>
        Should.Throw<CryptographicException>(() => _protector.Unprotect(_protector.Protect(Secret, UserId), Guid.NewGuid()));

    [Fact]
    public void Another_installation_key_cannot_read_it() =>
        Should.Throw<CryptographicException>(() => new AesGcmSecretProtector(Settings()).Unprotect(_protector.Protect(Secret, UserId), UserId));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")] // 5 bytes
    public void Missing_or_malformed_secret_key_stops_the_start(string? secretKey)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
                [AuthSettings.SecretKeyKey] = secretKey,
            })
            .Build();

        Should.Throw<InvalidOperationException>(() => AuthSettings.From(configuration)).Message.ShouldContain(AuthSettings.SecretKeyKey);
    }
}
