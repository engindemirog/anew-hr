using System.Security.Cryptography;
using AnewHr.Application.Common.Documents;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-8 (S3, S4): a CV part is stored as ciphertext under an HKDF subkey of the installation secret key, bound
/// to its organization, candidate, CV and part; moved anywhere else it does not open.
/// </summary>
public sealed class AesGcmCvSealerTests
{
    private static readonly byte[] InstallationKey = RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes);

    private static readonly CvBinding Binding = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), CvPart.Original);

    internal static AuthSettings Settings(byte[] secretKey) => AuthSettings.From(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AuthSettings.SigningKeyKey] = new string('s', AuthSettings.MinimumKeyBytes),
            [AuthSettings.SecretKeyKey] = Convert.ToBase64String(secretKey),
        })
        .Build());

    private readonly AesGcmCvSealer _sealer = new(Settings(InstallationKey));

    [Fact]
    public void AC8_a_file_round_trips_for_its_own_binding()
    {
        byte[] file = SyntheticCvs.TurkishPdf();

        _sealer.Open(_sealer.Seal(file, Binding), Binding).ShouldBe(file);
    }

    [Fact]
    public void AC8_the_sealed_value_neither_equals_the_file_nor_contains_its_text_and_differs_each_time()
    {
        byte[] file = SyntheticCvs.EnglishDocxWithPhrase();
        byte[] text = System.Text.Encoding.UTF8.GetBytes(SyntheticCvs.DistinctivePhrase);
        byte[] first = _sealer.Seal(text, Binding);
        byte[] sealedFile = _sealer.Seal(file, Binding);

        sealedFile.ShouldNotBe(file);
        first.AsSpan().IndexOf(text).ShouldBe(-1);
        _sealer.Seal(text, Binding).ShouldNotBe(first, "a new nonce every time");
        first[..2].ShouldBe("k1"u8.ToArray());
    }

    public static TheoryData<string, Func<CvBinding, CvBinding>> Elsewhere => new()
    {
        { "another organization", b => b with { TenantId = Guid.NewGuid() } },
        { "another candidate", b => b with { CandidateId = Guid.NewGuid() } },
        { "another CV", b => b with { CvId = Guid.NewGuid() } },
        { "the other part", b => b with { Part = CvPart.EvidenceText } },
    };

    [Theory]
    [MemberData(nameof(Elsewhere))]
    public void AC8_a_sealed_value_moved_elsewhere_does_not_open(string where, Func<CvBinding, CvBinding> move)
    {
        _ = where;
        byte[] sealedValue = _sealer.Seal("synthetic CV"u8, Binding);

        Should.Throw<CryptographicException>(() => _sealer.Open(sealedValue, move(Binding)));
    }

    [Fact]
    public void AC8_an_altered_value_or_another_installation_key_does_not_open()
    {
        byte[] sealedValue = _sealer.Seal("synthetic CV"u8, Binding);
        byte[] altered = (byte[])sealedValue.Clone();
        altered[^1] ^= 0x01;

        Should.Throw<CryptographicException>(() => _sealer.Open(altered, Binding));
        Should.Throw<CryptographicException>(() => _sealer.Open("k1"u8, Binding));
        Should.Throw<CryptographicException>(() => new AesGcmCvSealer(Settings(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes))).Open(sealedValue, Binding));
    }

    [Fact]
    public void AC8_the_cv_subkey_is_not_the_provider_key_subkey()
    {
        AesGcmCvSealer.SubkeyInfo.ShouldNotBe(AesGcmProviderKeyProtector.SubkeyInfo);
    }
}
