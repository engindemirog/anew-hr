using System.Security.Claims;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Infrastructure.Security;
using Microsoft.IdentityModel.JsonWebTokens;

namespace AnewHr.WebAPI.Security;

/// <summary>The signed-in person, read from a validated access token; nobody when the token is missing, invalid or expired.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;

    public bool IsAuthenticated => UserId is not null && TenantId is not null && Role is not null;

    public Guid? UserId => GuidClaim(JwtRegisteredClaimNames.Sub);

    public Guid? TenantId => GuidClaim(JwtAccessTokenIssuer.TenantClaim);

    public Guid? SessionId => GuidClaim(JwtAccessTokenIssuer.SessionClaim);

    public Role? Role =>
        Enum.TryParse(Principal?.FindFirstValue(JwtAccessTokenIssuer.RoleClaim), ignoreCase: false, out Role role)
        && Enum.IsDefined(role) ? role : null;

    private Guid? GuidClaim(string type) =>
        Guid.TryParse(Principal?.FindFirstValue(type), out Guid value) ? value : null;
}
