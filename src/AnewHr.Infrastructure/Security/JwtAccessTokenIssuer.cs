using System.Security.Claims;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AnewHr.Infrastructure.Security;

/// <summary>An HS256 access token carrying user, tenant, session and role; it lives 15 minutes.</summary>
public sealed class JwtAccessTokenIssuer(AuthSettings settings, TimeProvider timeProvider) : IAccessTokenIssuer
{
    public const string TenantClaim = "tid";
    public const string SessionClaim = "sid";
    public const string RoleClaim = "role";

    private static readonly JsonWebTokenHandler Handler = new();

    public AccessToken Issue(User user, Guid sessionId)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset expires = now + IAccessTokenIssuer.Lifetime;
        string token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AuthSettings.Issuer,
            Audience = AuthSettings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(TenantClaim, user.TenantId.ToString()),
                new Claim(SessionClaim, sessionId.ToString()),
                new Claim(RoleClaim, user.Role.ToString()),
            ]),
        });
        return new AccessToken(token, expires);
    }
}
