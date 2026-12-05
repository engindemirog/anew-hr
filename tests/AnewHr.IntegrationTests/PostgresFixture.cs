using AnewHr.IntegrationTests.Support;
using Npgsql;
using Testcontainers.PostgreSql;

namespace AnewHr.IntegrationTests;

/// <summary>
/// A fresh PostgreSQL + pgvector container per test run (docs/testing.md, Resource hygiene rule 5).
/// Disposed at the end of the run; Testcontainers' Ryuk reaps it even after a killed run.
/// On start it creates the two identities of spec 0012 as the container's administrator, as a deployment
/// does once: the owner identity (migrations, may create the databases) and the application identity (the
/// product's connection). Every connection string it hands out is the application identity's.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "pgvector/pgvector:0.8.7-pg18";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        .WithUsername(TestIdentities.Admin)
        .WithPassword(TestIdentities.AdminPassword)
        .Build();

    /// <summary>The application identity on the container's default database.</summary>
    public string ConnectionString => TestIdentities.AppOf(_container.GetConnectionString());

    /// <summary>The container's administrator, for test-only setup that no product identity may do.</summary>
    public string AdminConnectionString => _container.GetConnectionString();

    /// <summary>
    /// The application identity's connection string to a database of its own (created by the owner identity's
    /// migration): one fresh installation per test.
    /// </summary>
    public string NewInstallation() =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = $"install_{Guid.NewGuid():N}" }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await TestIdentities.ExecuteAsync(
            AdminConnectionString,
            $"""
            CREATE ROLE {TestIdentities.Owner} LOGIN CREATEDB PASSWORD '{TestIdentities.OwnerPassword}';
            CREATE ROLE {TestIdentities.App} LOGIN PASSWORD '{TestIdentities.AppPassword}';
            """);
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
