using System.Text;
using AnewHr.Infrastructure.Security;
using Shouldly;

namespace AnewHr.UnitTests.SecondFactors;

/// <summary>Spec 0004, AC-4: RFC 6238 codes, accepted at the current step and one either side only.</summary>
public sealed class TotpTests
{
    // RFC 6238, Appendix B: the SHA-1 seed and its 8-digit codes; a 6-digit code is the last six digits.
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_234_567_890);

    private readonly Rfc6238Totp _totp = new();

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1_111_111_109L, "081804")]
    [InlineData(1_111_111_111L, "050471")]
    [InlineData(1_234_567_890L, "005924")]
    [InlineData(2_000_000_000L, "279037")]
    [InlineData(20_000_000_000L, "353130")]
    public void Codes_match_the_rfc_6238_test_vectors(long unixSeconds, string expected) =>
        Rfc6238Totp.CodeAt(RfcSecret, Rfc6238Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))).ShouldBe(expected);

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Code_of_the_current_step_or_one_either_side_is_accepted_with_its_step(int offset)
    {
        long step = Rfc6238Totp.StepAt(Now) + offset;

        _totp.MatchStep(RfcSecret, Rfc6238Totp.CodeAt(RfcSecret, step), Now).ShouldBe(step);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void Code_two_steps_away_is_refused(int offset) =>
        _totp.MatchStep(RfcSecret, Rfc6238Totp.CodeAt(RfcSecret, Rfc6238Totp.StepAt(Now) + offset), Now).ShouldBeNull();

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("１２３４５６")] // full-width digits are not ASCII digits
    public void Malformed_code_is_refused(string code) => _totp.MatchStep(RfcSecret, code, Now).ShouldBeNull();

    [Fact]
    public void Spaces_inside_a_typed_code_do_not_matter()
    {
        string code = Rfc6238Totp.CodeAt(RfcSecret, Rfc6238Totp.StepAt(Now));

        _totp.MatchStep(RfcSecret, $"{code[..3]} {code[3..]}", Now).ShouldBe(Rfc6238Totp.StepAt(Now));
    }

    [Fact]
    public void Key_and_link_carry_the_base32_secret_for_the_app()
    {
        _totp.KeyOf(RfcSecret).ShouldBe("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"); // RFC 4648 base32 of the seed

        _totp.LinkOf(RfcSecret, "ada@example.org").ShouldBe(
            "otpauth://totp/ANEW%20HR%3Aada%40example.org?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=ANEW%20HR&algorithm=SHA1&digits=6&period=30");
    }

    [Fact]
    public void New_secrets_are_160_random_bits()
    {
        byte[] first = _totp.CreateSecret();

        first.Length.ShouldBe(20);
        _totp.CreateSecret().ShouldNotBe(first);
    }
}
