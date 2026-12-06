using System.Security.Cryptography;
using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Security;
using AnewHr.UnitTests.CandidateCvs;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>Spec 0016, AC-9 (S3, S4): a row's evidence is ciphertext under its own HKDF subkey, bound to its organization, assessment and criterion.</summary>
public sealed class AesGcmMatchEvidenceSealerTests
{
    private static readonly byte[] InstallationKey = RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes);

    private static readonly MatchEvidenceBinding Binding = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static readonly byte[] Plain = "{\"V\":1,\"E\":\"Distinctive explanation\",\"P\":[{\"T\":\"Distinctive passage\",\"N\":2}]}"u8.ToArray();

    private readonly AesGcmMatchEvidenceSealer _sealer = new(AesGcmCvSealerTests.Settings(InstallationKey));

    [Fact]
    public void AC9_evidence_round_trips_for_its_own_binding_and_its_bytes_hold_no_phrase()
    {
        byte[] sealedValue = _sealer.Seal(Plain, Binding);

        _sealer.Open(sealedValue, Binding).ShouldBe(Plain);
        sealedValue.AsSpan().IndexOf("Distinctive"u8).ShouldBe(-1);
        sealedValue[..2].ShouldBe("k1"u8.ToArray());
        _sealer.Seal(Plain, Binding).ShouldNotBe(sealedValue, "a new nonce every time");
    }

    public static TheoryData<string, Func<MatchEvidenceBinding, MatchEvidenceBinding>> Elsewhere => new()
    {
        { "another organization", b => b with { TenantId = Guid.NewGuid() } },
        { "another assessment", b => b with { AssessmentId = Guid.NewGuid() } },
        { "another criterion", b => b with { CriterionId = Guid.NewGuid() } },
    };

    [Theory]
    [MemberData(nameof(Elsewhere))]
    public void AC9_moved_to_another_binding_it_does_not_open(string kind, Func<MatchEvidenceBinding, MatchEvidenceBinding> move)
    {
        Should.Throw<CryptographicException>(() => _sealer.Open(_sealer.Seal(Plain, Binding), move(Binding)), kind);
    }

    [Fact]
    public void AC9_the_CV_sealer_s_subkey_does_not_open_match_evidence()
    {
        var cvSealer = new AesGcmCvSealer(AesGcmCvSealerTests.Settings(InstallationKey));
        byte[] sealedValue = _sealer.Seal(Plain, Binding);
        var cvBinding = new Application.Common.Documents.CvBinding(Binding.TenantId, Binding.AssessmentId, Binding.CriterionId, Application.Common.Documents.CvPart.EvidenceText);

        Should.Throw<CryptographicException>(() => cvSealer.Open(sealedValue, cvBinding));
        AesGcmMatchEvidenceSealer.SubkeyInfo.ShouldNotBe(AesGcmCvSealer.SubkeyInfo);
    }
}
