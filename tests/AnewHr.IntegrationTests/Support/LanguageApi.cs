using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace AnewHr.IntegrationTests.Support;

/// <summary>The language endpoints of spec 0006, called as the web app calls them.</summary>
public static class LanguageApi
{
    public static Task<ApiResult> LanguagesAsync(this AuthApi api, string? accessToken = null) =>
        api.SendAsync(HttpMethod.Get, "/api/v1/languages", accessToken: accessToken);

    public static Task<ApiResult> LanguageOverviewAsync(this AuthApi api, string accessToken) =>
        api.SendAsync(HttpMethod.Get, "/api/v1/languages/overview", accessToken: accessToken);

    public static Task<ApiResult> AddLanguageAsync(this AuthApi api, string accessToken, string tag, string name) =>
        api.SendAsync(HttpMethod.Post, "/api/v1/languages", new { tag, name }, accessToken);

    public static Task<ApiResult> MakeDefaultAsync(this AuthApi api, string accessToken, string tag) =>
        api.SendAsync(HttpMethod.Post, $"/api/v1/languages/{tag}/default", accessToken: accessToken);

    public static Task<ApiResult> RemoveLanguageAsync(this AuthApi api, string accessToken, string tag) =>
        api.SendAsync(HttpMethod.Delete, $"/api/v1/languages/{tag}", accessToken: accessToken);

    public static Task<ApiResult> TranslationsAsync(this AuthApi api, string accessToken, string tag) =>
        api.SendAsync(HttpMethod.Get, $"/api/v1/languages/{tag}/translations", accessToken: accessToken);

    public static Task<ApiResult> SetTranslationAsync(this AuthApi api, string accessToken, string tag, string key, string text) =>
        api.SendAsync(HttpMethod.Put, $"/api/v1/languages/{tag}/translations/{key}", new { text }, accessToken);

    public static Task<ApiResult> SetMyLanguageAsync(this AuthApi api, string accessToken, string tag) =>
        api.SendAsync(HttpMethod.Put, "/api/v1/auth/me/language", new { tag }, accessToken);

    /// <summary>The tags a list or overview answer holds, in its order.</summary>
    public static string[] Tags(this ApiResult result) =>
        result.Json.GetProperty("languages").EnumerateArray().Select(l => l.GetProperty("tag").GetString()!).ToArray();

    public static JsonElement Language(this ApiResult result, string tag) =>
        result.Json.GetProperty("languages").EnumerateArray().Single(l => l.GetProperty("tag").GetString() == tag);

    /// <summary>The language the signed-in person sees (spec 0006, AC-7).</summary>
    public static async Task<string> MyLanguageAsync(this AuthApi api, string accessToken) =>
        (await api.MeAsync(accessToken)).Json.GetProperty("language").GetString()!;
}

/// <summary>The texts endpoint with its cache headers (spec 0006, plan Risks: ETag, 304, no-cache).</summary>
public sealed record TextsResult(HttpStatusCode Status, string Body, string? ETag, string? CacheControl)
{
    public JsonElement Json => JsonDocument.Parse(Body).RootElement;

    public static async Task<TextsResult> GetAsync(HttpClient client, string tag, string? accessToken = null, string? ifNoneMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/languages/{tag}/texts");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (ifNoneMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return new TextsResult(
            response.StatusCode,
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            response.Headers.ETag?.ToString(),
            response.Headers.CacheControl?.ToString());
    }
}
