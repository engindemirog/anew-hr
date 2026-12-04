using System.Net;
using System.Security.Cryptography;
using System.Text;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using AnewHr.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>
/// Spec 0002, AC-9 (S5): a forged or altered access token never authenticates. Review round 1, L-3.
/// Every forgery starts from a genuine token's claims; a control proves the forging itself is sound.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TokenTamperingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly JsonWebTokenHandler Handler = new();

    private static Dictionary<string, object> ClaimsOf(string token)
    {
        var jwt = new JsonWebToken(token);
        return jwt.Claims
            .Where(c => c.Type is not ("iss" or "aud" or "exp" or "nbf" or "iat"))
            .ToDictionary(c => c.Type, c => (object)c.Value);
    }

    private static string Sign(string genuine, SecurityKey key, string issuer = AuthSettings.Issuer, string audience = AuthSettings.Audience, Action<Dictionary<string, object>>? change = null)
    {
        var jwt = new JsonWebToken(genuine);
        Dictionary<string, object> claims = ClaimsOf(genuine);
        change?.Invoke(claims);
        return Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            NotBefore = jwt.ValidFrom,
            Expires = jwt.ValidTo,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }

    private static string Base64Url(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));

    private async Task<(AnewHrApiFactory Factory, AuthApi Api, string Token, SecurityKey Key)> EmployeeSignedInAsync()
    {
        var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();
        Guid acme = await TestTenants.SetupTenantIdAsync(factory);
        await TestTenants.AddUserAsync(factory, acme, "Eve Employee", "eve@acme.test", Role.Employee);
        ApiResult signedIn = await api.SignInAsync("eve@acme.test");
        SecurityKey key = factory.Services.GetRequiredService<AuthSettings>().SigningKey;
        return (factory, api, signedIn.AccessToken, key);
    }

    [Fact]
    public async Task Control_a_token_resigned_with_the_real_key_is_accepted()
    {
        (AnewHrApiFactory factory, AuthApi api, string token, SecurityKey key) = await EmployeeSignedInAsync();
        await using AnewHrApiFactory _ = factory;

        (await api.MeAsync(Sign(token, key))).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_refused()
    {
        (AnewHrApiFactory factory, AuthApi api, string token, SecurityKey _) = await EmployeeSignedInAsync();
        await using AnewHrApiFactory host = factory;

        var otherKey = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(48));
        (await api.MeAsync(Sign(token, otherKey))).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unsigned_token_with_alg_none_is_refused()
    {
        (AnewHrApiFactory factory, AuthApi api, string token, SecurityKey _) = await EmployeeSignedInAsync();
        await using AnewHrApiFactory host = factory;

        string payload = token.Split('.')[1];
        string unsigned = $"{Base64Url("""{"alg":"none","typ":"JWT"}""")}.{payload}.";
        (await api.MeAsync(unsigned)).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("someone-else", AuthSettings.Audience)]
    [InlineData(AuthSettings.Issuer, "someone-else")]
    public async Task Token_for_another_issuer_or_audience_is_refused(string issuer, string audience)
    {
        (AnewHrApiFactory factory, AuthApi api, string token, SecurityKey key) = await EmployeeSignedInAsync();
        await using AnewHrApiFactory _ = factory;

        (await api.MeAsync(Sign(token, key, issuer, audience))).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Role_claim_changed_without_the_key_is_refused()
    {
        (AnewHrApiFactory factory, AuthApi api, string token, SecurityKey _) = await EmployeeSignedInAsync();
        await using AnewHrApiFactory host = factory;

        string[] parts = token.Split('.');
        string payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]));
        payload.ShouldContain("\"role\":\"Employee\"");
        string altered = $"{parts[0]}.{Base64Url(payload.Replace("\"role\":\"Employee\"", "\"role\":\"Admin\"", StringComparison.Ordinal))}.{parts[2]}";

        ApiResult refused = await api.UsersAsync(altered);
        refused.Status.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
