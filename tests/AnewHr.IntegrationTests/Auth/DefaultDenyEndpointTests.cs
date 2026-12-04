using System.Net;
using AnewHr.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.Auth;

/// <summary>
/// Spec 0002, AC-9: every route except the anonymous ones refuses a caller without a session. Spec 0005 adds
/// one anonymous route, the invited person's set-password, and routes with an id, which are called with one.
/// Spec 0006 adds two: the languages and the texts Setup and Sign in show.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DefaultDenyEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly HashSet<string> Anonymous =
    [
        "GET api/v1/system/status",
        "GET api/v1/setup",
        "POST api/v1/setup",
        "POST api/v1/auth/sign-in",
        "POST api/v1/auth/session",
        "POST api/v1/setup-links/password",
        "GET api/v1/languages",
        "GET api/v1/languages/{tag}/texts",
    ];

    [Fact]
    public async Task Every_secured_endpoint_refuses_without_session()
    {
        await using var factory = new AnewHrApiFactory(postgres.NewInstallation(), migrate: true);
        var api = new AuthApi(factory.CreateApiClient());
        await api.SetupAsync();

        List<(string Method, string Route)> routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (m, e.RoutePattern.RawText!)))
            .ToList();
        List<(string Method, string Route)> secured = routes.Where(r => !Anonymous.Contains($"{r.Method} {r.Route}")).ToList();

        Anonymous.ShouldBeSubsetOf(routes.Select(r => $"{r.Method} {r.Route}"));
        new[] { "GET api/v1/auth/me", "POST api/v1/auth/sign-out", "GET api/v1/users" }.ShouldBeSubsetOf(secured.Select(r => $"{r.Method} {r.Route}"));
        foreach ((string method, string route) in secured)
        {
            string path = System.Text.RegularExpressions.Regex.Replace(route, @"\{[^}]+\}", Guid.NewGuid().ToString());
            ApiResult result = await api.SendAsync(new HttpMethod(method), "/" + path, body: method == "GET" ? null : new { });
            result.Status.ShouldBe(HttpStatusCode.Unauthorized, $"{method} /{route}");
        }
    }
}
