using Npgsql;
using Testcontainers.PostgreSql;

namespace AnewHr.IntegrationTests;

/// <summary>
/// A fresh PostgreSQL + pgvector container per test run (docs/testing.md, Resource hygiene rule 5).
/// Disposed at the end of the run; Testcontainers' Ryuk reaps it even after a killed run.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "pgvector/pgvector:0.8.7-pg18";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>A connection string to a database of its own (created by the migration): one fresh installation per test.</summary>
    public string NewInstallation() =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = $"install_{Guid.NewGuid():N}" }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
