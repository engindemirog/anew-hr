using System.Net;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence;
using AnewHr.Persistence.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Spec 0012, AC-5 and AC-6 (ADR-0003): the migration run applies migrations as the owner identity, then the
/// application identity's rights and default rights; a later table is usable at once, a later append-only table is
/// limited by the next run, a second run changes no right; start-up migration needs the owner connection setting.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MigrationRunTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every right in the installation: tables and sequences, the schema, the database, the default rights.</summary>
    private const string RightsSql =
        """
        SELECT string_agg(x, E'\n' ORDER BY x) FROM (
            SELECT 'rel ' || relname || ' ' || coalesce(relacl::text, '-') FROM pg_class WHERE relnamespace = 'public'::regnamespace
            UNION ALL SELECT 'schema ' || coalesce(nspacl::text, '-') FROM pg_namespace WHERE nspname = 'public'
            UNION ALL SELECT 'database ' || coalesce(datacl::text, '-') FROM pg_database WHERE datname = current_database()
            UNION ALL SELECT 'default ' || defaclobjtype::text || ' ' || defaclacl::text FROM pg_default_acl
            UNION ALL SELECT 'migrations ' || count(*) FROM "__EFMigrationsHistory"
        ) s(x)
        """;

    private static IConfiguration Settings(string connectionString, string? owner) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}"] = connectionString,
                [$"ConnectionStrings:{PersistenceServiceRegistration.MigrationsConnectionStringName}"] = owner,
            })
            .Build();

    private static Task<int> RunAsync(string connectionString) =>
        DatabaseMigrator.RunMigrateOnlyAsync(Settings(connectionString, TestIdentities.OwnerOf(connectionString)), NullLoggerFactory.Instance, Ct);

    private static async Task<PostgresException> RefusedAsync(string connectionString, string sql) =>
        await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(connectionString, sql));

    [Fact]
    public async Task AC5_a_later_table_is_usable_and_a_later_append_only_table_is_limited()
    {
        string connectionString = postgres.NewInstallation();
        (await RunAsync(connectionString)).ShouldBe(0);

        // The owner adds tables after the run, as a later migration would.
        await TestIdentities.ExecuteAsync(
            TestIdentities.OwnerOf(connectionString),
            """
            CREATE TABLE later_notes (id serial PRIMARY KEY, body text NOT NULL);
            CREATE TABLE later_log (id serial PRIMARY KEY, body text NOT NULL);
            CREATE FUNCTION refuse_later_log_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'later_log is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            CREATE TRIGGER later_log_append_only BEFORE UPDATE OR DELETE ON later_log
                FOR EACH ROW EXECUTE FUNCTION refuse_later_log_rewrite();
            """);

        // No further step: read, add (its sequence included), change and remove.
        (await TestIdentities.ExecuteAsync(connectionString, "INSERT INTO later_notes (body) VALUES ('a'), ('b')")).ShouldBe(2);
        (await TestIdentities.ExecuteAsync(connectionString, "UPDATE later_notes SET body = 'c' WHERE body = 'a'")).ShouldBe(1);
        (await TestIdentities.ExecuteAsync(connectionString, "DELETE FROM later_notes WHERE body = 'b'")).ShouldBe(1);
        (await TestIdentities.ReadAsync(connectionString, "SELECT body FROM later_notes")).ShouldBe(["c"]);

        // Before the next run the new append-only table is held by its trigger alone.
        (await TestIdentities.ExecuteAsync(connectionString, "INSERT INTO later_log (body) VALUES ('first')")).ShouldBe(1);
        (await RefusedAsync(connectionString, "UPDATE later_log SET body = 'rewritten'")).MessageText.ShouldBe("later_log is append-only");

        (await RunAsync(connectionString)).ShouldBe(0);

        // After it: read and add only, the rest refused for lack of rights.
        (await TestIdentities.ExecuteAsync(connectionString, "INSERT INTO later_log (body) VALUES ('second')")).ShouldBe(1);
        (await TestIdentities.ReadAsync(connectionString, "SELECT body FROM later_log ORDER BY id")).ShouldBe(["first", "second"]);
        foreach (string sql in new[] { "UPDATE later_log SET body = 'rewritten'", "DELETE FROM later_log", "TRUNCATE later_log" })
        {
            PostgresException refused = await RefusedAsync(connectionString, sql);
            refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
            refused.MessageText.ShouldBe("permission denied for table later_log");
        }

        // The ordinary later table keeps its data rights.
        (await TestIdentities.ExecuteAsync(connectionString, "UPDATE later_notes SET body = 'd'")).ShouldBe(1);
    }

    [Fact]
    public async Task AC5_a_second_run_changes_no_right()
    {
        string connectionString = postgres.NewInstallation();
        (await RunAsync(connectionString)).ShouldBe(0);
        string owner = TestIdentities.OwnerOf(connectionString);
        string first = (await TestIdentities.ReadAsync(owner, RightsSql)).Single();

        (await RunAsync(connectionString)).ShouldBe(0);

        (await TestIdentities.ReadAsync(owner, RightsSql)).Single().ShouldBe(first);
        first.ShouldContain($"default r {{{TestIdentities.App}=arwd/{TestIdentities.Owner}}}");
        first.ShouldContain($"default S {{{TestIdentities.App}=rU/{TestIdentities.Owner}}}");
    }

    [Fact]
    public async Task AC6_startup_migration_runs_as_the_owner()
    {
        string connectionString = postgres.NewInstallation();
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(connectionString, migrate: true, logs: logs);

        // The product then serves: setup and sign-in work as the application identity.
        ApiResult setup = await new AuthApi(factory.CreateApiClient()).SetupAsync();
        setup.Status.ShouldBe(HttpStatusCode.NoContent);
        (await new AuthApi(factory.CreateApiClient()).SignInAsync("ada@acme.test")).Status.ShouldBe(HttpStatusCode.OK);

        logs.Lines.ShouldContain(line => line.Contains("Database migrations and the application identity's rights are applied"));
        string owner = TestIdentities.OwnerOf(connectionString);
        (await TestIdentities.ReadAsync(owner, "SELECT DISTINCT relowner::regrole::text FROM pg_class WHERE relnamespace = 'public'::regnamespace"))
            .ShouldBe([TestIdentities.Owner]);
        (await TestIdentities.ReadAsync(owner, "SELECT datdba::regrole::text FROM pg_database WHERE datname = current_database()")).ShouldBe([TestIdentities.Owner]);
        int migrations = typeof(AnewHr.Persistence.Contexts.AnewHrDbContext).Assembly.GetTypes()
            .Count(t => t.GetCustomAttributes(typeof(Microsoft.EntityFrameworkCore.Migrations.MigrationAttribute), false).Length > 0);
        (await TestIdentities.ReadAsync(owner, "SELECT count(*) FROM \"__EFMigrationsHistory\"")).ShouldBe([migrations.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
    }

    [Fact]
    public async Task AC6_after_startup_migration_no_owner_session_stays_open()
    {
        // The owner identity's connection is closed with the migration run, not left idle in the serving
        // process's pool (VERIFY round 1, Info-1). Read as the administrator: no owner connection of the test's own.
        string connectionString = postgres.NewInstallation();
        string database = new NpgsqlConnectionStringBuilder(connectionString).Database!;
        await using var factory = new AnewHrApiFactory(connectionString, migrate: true);
        (await factory.CreateClient().GetAsync("/api/v1/system/status", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        string sessions = $"SELECT count(*) FROM pg_stat_activity WHERE usename = '{TestIdentities.Owner}' AND datname = '{database}'";
        string count = "";
        for (int attempt = 0; attempt < 50 && count != "0"; attempt++)
        {
            // A closed session leaves pg_stat_activity a moment after its client hangs up.
            count = (await TestIdentities.ReadAsync(postgres.AdminConnectionString, sessions)).Single();
            if (count != "0")
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
            }
        }

        count.ShouldBe("0", "an owner session is still open on the installation's database after start");
    }

    [Fact]
    public async Task AC6_without_an_owner_connection_nothing_is_migrated()
    {
        string connectionString = postgres.NewInstallation();
        string database = new NpgsqlConnectionStringBuilder(connectionString).Database!;
        await TestIdentities.ExecuteAsync(postgres.AdminConnectionString, $"CREATE DATABASE {database} OWNER {TestIdentities.Owner}");
        var logs = new CapturingLoggerProvider();

        await using var factory = new AnewHrApiFactory(connectionString, migrate: true, logs: logs, migrationsConnectionString: "");
        _ = factory.Services;

        logs.Lines.ShouldContain(line => line.Contains("Database migration skipped: ConnectionStrings:AnewHrMigrations (the owner identity) is not set"));
        logs.Lines.ShouldNotContain(line => line.Contains("Database migrations and the application identity's rights are applied"));
        // No attempt at all: a fallback to the product's own connection that still logs "skipped" fails as the
        // application identity, so it would leave the schema empty too, but not this log clean (VERIFY round 1, L-2).
        logs.Lines.ShouldNotContain(line => line.Contains("Database migration failed"));
        string owner = TestIdentities.OwnerOf(connectionString);
        (await TestIdentities.ReadAsync(owner, "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NULL")).ShouldBe(["True"]);
        (await TestIdentities.ReadAsync(owner, "SELECT count(*) FROM pg_class WHERE relnamespace = 'public'::regnamespace"))
            .ShouldBe(["0"]);
    }
}
