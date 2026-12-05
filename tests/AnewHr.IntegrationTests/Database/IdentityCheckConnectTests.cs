using System.Net;
using System.Net.Sockets;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence;
using AnewHr.Persistence.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Spec 0012, AC-8, review round 1 L-1 (with VERIFY L-1): how the start-up identity check connects. A database
/// that is not ready yet (57P03, 53300, a refused or timed-out connection) is tried again with a bounded backoff
/// and checked once it answers; one that stays unreachable for the whole window is skipped as unreachable; a
/// refused login or database (28000, 28P01, 3D000) or an unusable setting is skipped at once as "cannot connect",
/// with its SQLSTATE and the server's text, never as "unreachable" and never with a credential. The retry runs on
/// <see cref="InstantClock"/>, so its window passes in no real time.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IdentityCheckConnectTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string NotReady = "Database identity check: the database is not ready";
    private const string Unreachable = "Database identity check skipped: the database is unreachable";
    private const string CannotConnect = "Database identity check skipped: cannot connect to the database";
    private const string Passed = "Database identity check passed";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DatabaseConnectRetry Retry(InstantClock clock, TimeSpan? window = null, TimeSpan? attemptLimit = null) =>
        DatabaseConnectRetry.Default with
        {
            Clock = clock,
            Window = window ?? DatabaseConnectRetry.Default.Window,
            AttemptLimit = attemptLimit ?? DatabaseConnectRetry.Default.AttemptLimit,
        };

    private static async Task<CapturingLoggerProvider> CheckAsync(string connectionString, DatabaseConnectRetry retry)
    {
        var logs = new CapturingLoggerProvider();
        using ILoggerFactory loggerFactory = LoggerFactory.Create(logging => logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName}"] = connectionString,
            })
            .Build();

        await DatabaseIdentityCheck.EnsureLeastPrivilegeAsync(configuration, loggerFactory, retry, Ct);
        return logs;
    }

    private static int Count(CapturingLoggerProvider logs, string text) => logs.Lines.Count(line => line.Contains(text, StringComparison.Ordinal));

    [Theory]
    [InlineData("57P03", "the database system is starting up")]
    [InlineData("53300", "sorry, too many clients already")]
    [InlineData("08006", "connection failure")]
    public async Task L1_a_transient_refusal_is_tried_again_for_the_whole_window_then_skipped_as_unreachable(string sqlState, string message)
    {
        await using var server = new RefusingPostgresServer(sqlState, message);
        var clock = new InstantClock();
        string password = TestIdentities.NewPassword();

        CapturingLoggerProvider logs = await CheckAsync(server.ConnectionString(password), Retry(clock));

        // 0.5 s doubling to 5 s across 30 s: attempts at 0, 0.5, 1.5, 3.5, 7.5, 12.5, 17.5, 22.5, 27.5 and 30 s
        // (the driver itself may send a start-up message more than once per attempt).
        server.Startups.ShouldBeGreaterThanOrEqualTo(10);
        clock.Elapsed.ShouldBe(DatabaseConnectRetry.Default.Window);
        clock.Waits.Max().ShouldBe(DatabaseConnectRetry.Default.MaxDelay);
        Count(logs, $"{NotReady} ({sqlState}: {message})").ShouldBe(9);
        logs.Lines.ShouldContain(line => line.Contains($"{Unreachable} ({sqlState}: {message}) after 10 attempt(s)"));
        Count(logs, CannotConnect).ShouldBe(0);
        logs.Lines.ShouldAllBe(line => !line.Contains(password));
    }

    [Theory]
    [InlineData("28000", "no pg_hba.conf entry for host \"127.0.0.1\", user \"anewhr_app\", database \"anewhr\"")]
    [InlineData("28P01", "password authentication failed for user \"anewhr_app\"")]
    [InlineData("3D000", "database \"anewhr\" does not exist")]
    public async Task L1_a_refused_login_or_database_is_skipped_at_once_as_cannot_connect(string sqlState, string message)
    {
        await using var server = new RefusingPostgresServer(sqlState, message);
        var clock = new InstantClock();
        string password = TestIdentities.NewPassword();

        CapturingLoggerProvider logs = await CheckAsync(server.ConnectionString(password), Retry(clock));

        server.Startups.ShouldBeGreaterThanOrEqualTo(1);
        clock.Waits.ShouldBeEmpty();
        logs.Lines.ShouldContain(line => line.Contains($"{CannotConnect} ({sqlState}: {message})"));
        Count(logs, Unreachable).ShouldBe(0);
        Count(logs, NotReady).ShouldBe(0);
        logs.Lines.ShouldAllBe(line => !line.Contains(password));
    }

    [Fact]
    public async Task L1_too_many_connections_on_the_real_database_is_waited_out_and_the_identity_checked()
    {
        // A login the server refuses with 53300 until the administrator lifts its connection limit, during the first wait.
        string installation = postgres.NewInstallation();
        await using (var factory = new AnewHrApiFactory(installation, migrate: true))
        {
            _ = factory.Services;
        }

        string role = $"busy_{Guid.NewGuid():N}"[..20];
        string password = TestIdentities.NewPassword();
        string admin = TestIdentities.AdminOf(installation);
        await TestIdentities.ExecuteAsync(admin, $"CREATE ROLE {role} LOGIN CONNECTION LIMIT 0 PASSWORD '{password}'");
        var clock = new InstantClock(onWait: _ =>
            TestIdentities.ExecuteAsync(admin, $"ALTER ROLE {role} CONNECTION LIMIT -1").GetAwaiter().GetResult());

        CapturingLoggerProvider logs = await CheckAsync(TestIdentities.As(installation, role, password), Retry(clock));

        clock.Waits.Count.ShouldBe(1);
        logs.Lines.ShouldContain(line => line.Contains($"{NotReady} (53300: too many connections for role \"{role}\")"));
        logs.Lines.ShouldContain(line => line.Contains($"{Passed}: '{role}'"));
        Count(logs, Unreachable).ShouldBe(0);
        logs.Lines.ShouldAllBe(line => !line.Contains(password));
    }

    [Fact]
    public async Task L1_a_wrong_password_on_the_real_database_is_cannot_connect_with_its_sqlstate()
    {
        string installation = postgres.NewInstallation();
        string wrong = TestIdentities.NewPassword();
        var clock = new InstantClock();

        CapturingLoggerProvider logs = await CheckAsync(TestIdentities.As(installation, TestIdentities.App, wrong), Retry(clock));

        clock.Waits.ShouldBeEmpty();
        logs.Lines.ShouldContain(line => line.Contains($"{CannotConnect} (28P01: password authentication failed for user \"{TestIdentities.App}\")"));
        Count(logs, Unreachable).ShouldBe(0);
        logs.Lines.ShouldAllBe(line => !line.Contains(wrong) && !line.Contains(TestIdentities.AppPassword));
    }

    [Fact]
    public async Task L1_a_missing_database_on_the_real_server_is_cannot_connect_with_its_sqlstate()
    {
        string installation = postgres.NewInstallation();
        string missing = TestIdentities.AppOf(installation).Replace(
            $"Database={new Npgsql.NpgsqlConnectionStringBuilder(installation).Database}", "Database=no_such_database", StringComparison.Ordinal);
        var clock = new InstantClock();

        CapturingLoggerProvider logs = await CheckAsync(missing, Retry(clock));

        clock.Waits.ShouldBeEmpty();
        logs.Lines.ShouldContain(line => line.Contains($"{CannotConnect} (3D000: database \"no_such_database\" does not exist)"));
        Count(logs, Unreachable).ShouldBe(0);
    }

    [Fact]
    public async Task L1_a_refused_socket_is_tried_again_then_skipped_as_unreachable()
    {
        string password = TestIdentities.NewPassword();
        var clock = new InstantClock();

        CapturingLoggerProvider logs = await CheckAsync(
            $"Host=127.0.0.1;Port=1;Database=anewhr;Username=anewhr_app;Password={password}", Retry(clock, window: TimeSpan.FromSeconds(1)));

        // 0.5 s, then the 0.5 s left: three attempts.
        clock.Waits.Count.ShouldBe(2);
        Count(logs, NotReady).ShouldBe(2);
        logs.Lines.ShouldContain(line => line.Contains($"{Unreachable} (NpgsqlException (SocketException)) after 3 attempt(s)"));
        Count(logs, CannotConnect).ShouldBe(0);
        logs.Lines.ShouldAllBe(line => !line.Contains(password));
    }

    [Fact]
    public async Task L1_a_connection_that_never_answers_times_out_each_attempt_then_is_skipped_as_unreachable()
    {
        // Accepts the TCP connection, never answers the start-up message.
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        int port = ((IPEndPoint)silent.LocalEndpoint).Port;
        var clock = new InstantClock();
        var wall = System.Diagnostics.Stopwatch.StartNew();

        // The setting's own 30 s timeout is cut to the attempt limit: three attempts of about a second each.
        CapturingLoggerProvider logs = await CheckAsync(
            $"Host=127.0.0.1;Port={port};Database=anewhr;Username=anewhr_app;Password=p;SSL Mode=Disable;Timeout=30;Pooling=false",
            Retry(clock, window: TimeSpan.FromSeconds(1), attemptLimit: TimeSpan.FromSeconds(1)));

        wall.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20), "each attempt ends at its limit, not at the setting's 30 s");
        clock.Waits.Count.ShouldBe(2);
        Count(logs, NotReady).ShouldBe(2);
        logs.Lines.ShouldContain(line => line.Contains(Unreachable) && line.Contains("after 3 attempt(s)"));
        Count(logs, CannotConnect).ShouldBe(0);
    }

    [Fact]
    public async Task L1_an_unusable_setting_is_cannot_connect_not_unreachable()
    {
        var clock = new InstantClock();

        CapturingLoggerProvider logs = await CheckAsync("Host=127.0.0.1;No Such Keyword=1", Retry(clock));

        clock.Waits.ShouldBeEmpty();
        logs.Lines.ShouldContain(line => line.Contains($"{CannotConnect} (ArgumentException"));
        Count(logs, Unreachable).ShouldBe(0);
    }
}
