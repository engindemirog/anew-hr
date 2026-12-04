using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AnewHr.WebAPI.Security;

namespace AnewHr.IntegrationTests.Support;

public sealed record ApiResult(HttpStatusCode Status, string Body, string? SessionCookie)
{
    public JsonElement Json => JsonDocument.Parse(Body).RootElement;

    public string? Code => Body.Length > 0 && Json.TryGetProperty("code", out JsonElement code) ? code.GetString() : null;

    public string AccessToken => Json.GetProperty("accessToken").GetString()!;
}

/// <summary>Calls the API as the web app does: access token in the header, session token in the cookie.</summary>
public sealed class AuthApi(HttpClient client)
{
    public const string StrongPassword = "correct horse battery staple";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Task<ApiResult> SetupAsync(string organization = "Acme", string fullName = "Ada Admin", string email = "ada@acme.test", string password = StrongPassword) =>
        SendAsync(HttpMethod.Post, "/api/v1/setup", new { organizationName = organization, fullName, email, password });

    public Task<ApiResult> SignInAsync(string email, string password = StrongPassword) =>
        SendAsync(HttpMethod.Post, "/api/v1/auth/sign-in", new { email, password });

    public Task<ApiResult> ContinueAsync(string? sessionCookie) =>
        SendAsync(HttpMethod.Post, "/api/v1/auth/session", cookie: sessionCookie);

    public Task<ApiResult> SignOutAsync(string accessToken) =>
        SendAsync(HttpMethod.Post, "/api/v1/auth/sign-out", accessToken: accessToken);

    public Task<ApiResult> MeAsync(string? accessToken) => SendAsync(HttpMethod.Get, "/api/v1/auth/me", accessToken: accessToken);

    public Task<ApiResult> UsersAsync(string? accessToken) => SendAsync(HttpMethod.Get, "/api/v1/users", accessToken: accessToken);

    public async Task<ApiResult> SendAsync(HttpMethod method, string path, object? body = null, string? accessToken = null, string? cookie = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookie.Name}={cookie}");
        }

        using HttpResponseMessage response = await client.SendAsync(request, Ct);
        string text = await response.Content.ReadAsStringAsync(Ct);
        return new ApiResult(response.StatusCode, text, ReadSessionCookie(response));
    }

    private static string? ReadSessionCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values))
        {
            return null;
        }

        string? header = values.FirstOrDefault(v => v.StartsWith(RefreshCookie.Name + "=", StringComparison.Ordinal));
        string? value = header?.Split(';')[0][(RefreshCookie.Name.Length + 1)..];
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
