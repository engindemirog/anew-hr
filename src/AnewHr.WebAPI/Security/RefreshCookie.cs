using AnewHr.Domain.Identity;

namespace AnewHr.WebAPI.Security;

/// <summary>
/// The single-use session token travels only in this cookie: HttpOnly (script cannot read it),
/// Secure, SameSite=Strict, and sent only to the auth endpoints (docs/security.md).
/// </summary>
public static class RefreshCookie
{
    public const string Name = "anewhr_session";
    public const string Path = "/api/v1/auth";

    public static void Write(HttpResponse response, string sessionToken, DateTimeOffset now) =>
        response.Cookies.Append(Name, sessionToken, Options(now + Session.IdleLimit));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(null));

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}
