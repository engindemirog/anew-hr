using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AnewHr.WebAPI.Security;

namespace AnewHr.IntegrationTests.Support;

public sealed record ApiResult(HttpStatusCode Status, string Body, string? SessionCookie, string? CacheControl = null)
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

    public Task<ApiResult> UserAsync(string accessToken, Guid userId) => SendAsync(HttpMethod.Get, $"/api/v1/users/{userId}", accessToken: accessToken);

    public Task<ApiResult> AddUserAsync(string accessToken, string fullName, string email, string role = "Employee") =>
        SendAsync(HttpMethod.Post, "/api/v1/users", new { fullName, email, role }, accessToken);

    public Task<ApiResult> IssueSetupLinkAsync(string accessToken, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/setup-link", accessToken: accessToken);

    public Task<ApiResult> ChangeRoleAsync(string accessToken, Guid userId, string role) =>
        SendAsync(HttpMethod.Put, $"/api/v1/users/{userId}/role", new { role }, accessToken);

    public Task<ApiResult> DeactivateAsync(string accessToken, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/deactivate", accessToken: accessToken);

    public Task<ApiResult> ReactivateAsync(string accessToken, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/reactivate", accessToken: accessToken);

    public Task<ApiResult> ResetSecondFactorAsync(string accessToken, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/second-factor/reset", accessToken: accessToken);

    public Task<ApiResult> SetPasswordAsync(string token, string password = StrongPassword, string? repeatPassword = null) =>
        SendAsync(HttpMethod.Post, "/api/v1/setup-links/password", new { token, password, repeatPassword = repeatPassword ?? password });

    public Task<ApiResult> VerifyCodeAsync(string accessToken, string? code = null, string? recoveryCode = null) =>
        SendAsync(HttpMethod.Post, "/api/v1/auth/second-factor", new { code, recoveryCode }, accessToken);

    public Task<ApiResult> StartEnrolmentAsync(string accessToken) =>
        SendAsync(HttpMethod.Post, "/api/v1/second-factor/enrolment", accessToken: accessToken);

    public Task<ApiResult> ConfirmEnrolmentAsync(string accessToken, string code) =>
        SendAsync(HttpMethod.Post, "/api/v1/second-factor/enrolment/confirm", new { code }, accessToken);

    public Task<ApiResult> DisableSecondFactorAsync(string accessToken, string code) =>
        SendAsync(HttpMethod.Post, "/api/v1/second-factor/disable", new { code }, accessToken);

    public Task<ApiResult> SecondFactorStatusAsync(string accessToken) =>
        SendAsync(HttpMethod.Get, "/api/v1/second-factor", accessToken: accessToken);

    /// <summary>The keys this client enrolled, by normalized e-mail, and the newest step it used: it plays the app.</summary>
    private readonly Dictionary<string, (string Key, long LastStep)> _apps = [];

    /// <summary>The typed key enrolled for this login by <see cref="SignInFullyAsync"/>.</summary>
    public string KeyOf(string email) => _apps[email.Trim().ToUpperInvariant()].Key;

    /// <summary>
    /// Signs in through whatever second step is due (spec 0004): enrols a mandatory role on first
    /// sign-in, and answers the code step with the next unused code of the enrolled key. The result
    /// carries the access token and the session cookie of the completed session.
    /// </summary>
    public async Task<ApiResult> SignInFullyAsync(string email, TimeProvider? clock = null, string password = StrongPassword)
    {
        clock ??= TimeProvider.System;
        string login = email.Trim().ToUpperInvariant();
        ApiResult signedIn = await SignInAsync(email, password);
        if (signedIn.Status != HttpStatusCode.OK)
        {
            return signedIn;
        }

        switch (signedIn.Json.GetProperty("stage").GetString())
        {
            case "PendingEnrolment":
                string key = (await StartEnrolmentAsync(signedIn.AccessToken)).Json.GetProperty("key").GetString()!;
                long step = TotpClock.StepAt(clock.GetUtcNow());
                _apps[login] = (key, step);
                return await ConfirmEnrolmentAsync(signedIn.AccessToken, TotpClock.CodeAt(key, step));
            case "PendingSecondFactor":
                (string enrolledKey, long lastStep) = _apps[login];
                long now = TotpClock.StepAt(clock.GetUtcNow());
                long next = Math.Max(lastStep + 1, now - 1); // a code is accepted once: take the next unused step
                if (next > now + 1)
                {
                    throw new InvalidOperationException("Every code of this time window is used: advance the clock.");
                }

                _apps[login] = (enrolledKey, next);
                return await VerifyCodeAsync(signedIn.AccessToken, TotpClock.CodeAt(enrolledKey, next));
            default:
                return signedIn;
        }
    }

    /// <summary>
    /// Spec 0023: the next unused code of the app enrolled for this login, for a step-up after sign-in (a code is accepted
    /// once and steps only move forward). Throws when every code of the time window is used: the caller advances the clock.
    /// </summary>
    public string NextCode(string email, TimeProvider clock)
    {
        string login = email.Trim().ToUpperInvariant();
        (string key, long lastStep) = _apps[login];
        long now = TotpClock.StepAt(clock.GetUtcNow());
        long next = Math.Max(lastStep + 1, now - 1);
        if (next > now + 1)
        {
            throw new InvalidOperationException("Every code of this time window is used: advance the clock.");
        }

        _apps[login] = (key, next);
        return TotpClock.CodeAt(key, next);
    }

    /// <param name="cancellationToken">Spec 0014: a request the caller abandons, as a person leaving the screen; the test's own by default.</param>
    public async Task<ApiResult> SendAsync(HttpMethod method, string path, object? body = null, string? accessToken = null, string? cookie = null, CancellationToken? cancellationToken = null)
    {
        CancellationToken token = cancellationToken ?? Ct;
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

        using HttpResponseMessage response = await client.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        return new ApiResult(response.StatusCode, text, ReadSessionCookie(response), response.Headers.CacheControl?.ToString());
    }

    /// <summary>Spec 0015: a request with any content (a multipart upload), answering the whole response; the caller disposes it.</summary>
    public async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, HttpContent? content, string? accessToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await client.SendAsync(request, Ct);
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
