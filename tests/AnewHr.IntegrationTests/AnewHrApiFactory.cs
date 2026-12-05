using System.Security.Cryptography;
using AnewHr.Infrastructure.Engine;
using AnewHr.Infrastructure.Security;
using AnewHr.Persistence;
using AnewHr.Persistence.Services;
using Microsoft.AspNetCore.Hosting;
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
        builder.ConfigureTestServices(services =>
        {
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

    /// <summary>A client on https (the session cookie is Secure) that does not keep cookies: tests pass them explicitly.</summary>
    public HttpClient CreateApiClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
}
