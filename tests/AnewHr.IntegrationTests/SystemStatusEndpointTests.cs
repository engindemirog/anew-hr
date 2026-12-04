using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;
using Shouldly;

namespace AnewHr.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class SystemStatusEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string StatusPath = "/api/v1/system/status";

    private static async Task<(HttpStatusCode Code, string Body, TimeSpan Elapsed)> GetStatusAsync(string connectionString)
    {
        await using var factory = new AnewHrApiFactory(connectionString);
        using HttpClient client = factory.CreateClient();
        _ = factory.Services; // start the host before timing the request
        var clock = Stopwatch.StartNew();
        using HttpResponseMessage response = await client.GetAsync(StatusPath, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (response.StatusCode, body, clock.Elapsed);
    }

    private static JsonElement Parse(string body) => JsonDocument.Parse(body).RootElement;

    [Fact]
    public async Task Healthy_when_database_reachable()
    {
        (HttpStatusCode code, string body, _) = await GetStatusAsync(postgres.ConnectionString);

        code.ShouldBe(HttpStatusCode.OK);
        JsonElement json = Parse(body);
        json.GetProperty("status").GetString().ShouldBe("Healthy");
        json.GetProperty("database").GetString().ShouldBe("Reachable");
        json.GetProperty("version").GetString().ShouldBe("0.1.0");
    }

    [Fact]
    public async Task Degraded_when_database_unreachable_and_no_details_leak()
    {
        const string refusedHost = "127.0.0.1";
        string connectionString = $"Host={refusedHost};Port=1;Database=anewhr;Username=leaky_user;Password=leaky_secret;Timeout=15";

        (HttpStatusCode code, string body, _) = await GetStatusAsync(connectionString);

        code.ShouldBe(HttpStatusCode.OK);
        JsonElement json = Parse(body);
        json.GetProperty("status").GetString().ShouldBe("Degraded");
        json.GetProperty("database").GetString().ShouldBe("Unreachable");
        json.EnumerateObject().Select(p => p.Name).ShouldBe(["status", "version", "database"], ignoreOrder: true);
        foreach (string secret in new[] { refusedHost, "Port", "leaky_user", "leaky_secret", "Host", "Exception", "Npgsql", " at " })
        {
            body.ShouldNotContain(secret, Case.Insensitive);
        }
    }

    [Fact]
    public async Task Degraded_within_five_seconds_when_database_does_not_answer()
    {
        // A local listener that accepts the TCP connection (the OS completes the handshake from the
        // backlog) but never answers the PostgreSQL startup message: the probe must hit its limit.
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();
        int port = ((IPEndPoint)silentServer.LocalEndpoint).Port;
        string silent = $"Host=127.0.0.1;Port={port};Database=anewhr;Username=u;Password=p;Timeout=30";

        (HttpStatusCode code, string body, TimeSpan elapsed) = await GetStatusAsync(silent);

        code.ShouldBe(HttpStatusCode.OK);
        Parse(body).GetProperty("database").GetString().ShouldBe("Unreachable");
        elapsed.ShouldBeGreaterThanOrEqualTo(GetSystemStatusQueryHandler.DatabaseProbeLimit, "the timeout path was taken, not a refusal");
        elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }
}
