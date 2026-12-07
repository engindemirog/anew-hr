using System.Security.Cryptography;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Security;
using AnewHr.Persistence;
using AnewHr.Persistence.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AnewHr.IntegrationTests;

/// <summary>
/// The real host in Production mode. A fresh signing key and secret key per factory (never a committed one);
/// optionally migrated by the owner identity of the same database (spec 0012), with a movable clock and captured logs.
/// Spec 0013, AC-9: the provider client's network is <see cref="ProviderNetwork"/>, which refuses every request, so no
/// test reaches a real provider.
/// </summary>
public sealed class AnewHrApiFactory(
    string connectionString,
    bool migrate = false,
    TimeProvider? timeProvider = null,
    ILoggerProvider? logs = null,
    Action<IServiceCollection>? replaceServices = null,
    string? migrationsConnectionString = null) : WebApplicationFactory<Program>
{
    /// <summary>The network of the provider client: refuses and counts every request (spec 0013, AC-9).</summary>
    public Support.RefusingProviderHandler ProviderNetwork { get; } = new();

    /// <summary>
    /// One attempt: a test host never waits for an unreachable database. The retry itself is proven by
    /// <c>Database/IdentityCheckConnectTests</c> on a clock the test moves.
    /// </summary>
    public static DatabaseConnectRetry OneAttempt { get; } = DatabaseConnectRetry.Default with { Window = TimeSpan.Zero };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Production behaviour for error responses: no developer exception page.
        builder.UseEnvironment("Production");
        builder.UseSetting($"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}", connectionString);
        // The owner identity of the same database migrates (spec 0012); "" sets none, so nothing is migrated.
        builder.UseSetting(
            $"ConnectionStrings:{PersistenceServiceRegistration.MigrationsConnectionStringName}",
            migrationsConnectionString ?? Support.TestIdentities.OwnerOf(connectionString));
        builder.UseSetting(AuthSettings.SigningKeyKey, Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting(AuthSettings.SecretKeyKey, Convert.ToBase64String(RandomNumberGenerator.GetBytes(AuthSettings.SecretKeyBytes)));
        builder.UseSetting(DatabaseMigrator.MigrateOnStartupKey, migrate ? "true" : "false");
        builder.UseSetting(AnewHr.Infrastructure.Webhooks.WebhookSettings.WorkerEnabledKey, "false");
        builder.ConfigureTestServices(services =>
        {
            // Spec 0024: no test asks a real DNS server; the worker runs only when a test drives it (Webhooks:Worker:Enabled).
            services.RemoveAll<AnewHr.Application.Common.Integrations.IHostResolver>();
            services.AddSingleton<Support.TestHostResolver>();
            services.AddSingleton<AnewHr.Application.Common.Integrations.IHostResolver>(sp => sp.GetRequiredService<Support.TestHostResolver>());

            if (timeProvider is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(timeProvider);
            }

            services.RemoveAll<DatabaseConnectRetry>();
            services.AddSingleton(OneAttempt);

            services.AddHttpClient(AnthropicProviderAdapter.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => ProviderNetwork);

            replaceServices?.Invoke(services);

            if (logs is not null)
            {
                // A provider rule: appsettings.json's "Default: Information" would otherwise hide Debug/Trace lines
                // from the capture, and a secret logged at those levels would pass unseen (VERIFY F-1).
                services.AddLogging(logging => logging
                    .AddProvider(logs)
                    .SetMinimumLevel(LogLevel.Trace)
                    .AddFilter<Support.CapturingLoggerProvider>(null, LogLevel.Trace));
            }
        });
    }

    private bool _kestrel;

    /// <summary>
    /// Serves on a real Kestrel server on a free loopback port instead of the test server (spec 0015, fix round 1, VERIFY F1:
    /// the request size limit is Kestrel's). Call before the first client.
    /// </summary>
    public void UseKestrelServer()
    {
        _kestrel = true;
        UseKestrel(0);
    }

    /// <summary>
    /// A client that does not keep cookies (tests pass them explicitly): on https for the test server (the session cookie is
    /// Secure), on Kestrel's own address when it serves.
    /// </summary>
    public HttpClient CreateApiClient()
    {
        var baseAddress = new Uri("https://localhost");
        if (_kestrel)
        {
            StartServer();
            baseAddress = new Uri(Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First());
        }

        return CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = baseAddress, HandleCookies = false });
    }
}
