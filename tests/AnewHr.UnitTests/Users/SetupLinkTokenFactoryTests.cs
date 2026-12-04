using System.Security.Cryptography;
using System.Text;
using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Security;
using Shouldly;

namespace AnewHr.UnitTests.Users;

/// <summary>Spec 0005, AC-11 and Constraints: at least 128 random bits in the link, only a hash stored.</summary>
public sealed class SetupLinkTokenFactoryTests
{
    private readonly SetupLinkTokenFactory _factory = new();

    [Fact]
    public void A_token_carries_256_random_bits_in_url_safe_text()
    {
        SetupLinkToken token = _factory.Create();

        token.Token.Length.ShouldBe(43); // 32 bytes in base64url without padding
        token.Token.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
        Enumerable.Range(0, 100).Select(_ => _factory.Create().Token).Distinct().Count().ShouldBe(100);
    }

    [Fact]
    public void Only_the_sha256_of_the_token_is_kept()
    {
        SetupLinkToken token = _factory.Create();

        token.Hash.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token.Token))));
        token.Hash.ShouldNotContain(token.Token);
        _factory.HashOf(token.Token).ShouldBe(token.Hash);
    }

    [Fact]
    public void The_token_never_prints()
    {
        SetupLinkToken token = _factory.Create();

        token.ToString().ShouldNotContain(token.Token);
    }
}
