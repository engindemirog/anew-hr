using System.Net;
using System.Net.Sockets;
using AnewHr.IntegrationTests.Support;
using Shouldly;
using static AnewHr.IntegrationTests.Support.ProductProcess;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Spec 0012, AC-7 (ADR-0003): the migrate-only run is the product's own program started as
/// <c>dotnet AnewHr.WebAPI.dll migrate</c>. It applies migrations and rights and exits with success without
/// listening; on an unreachable database or a failing migration it exits with failure, and its log names the
/// failure without a credential. The process is killed with its tree if it outlives the limit (Resource hygiene 1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class MigrateOnlyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Run> MigrateOnlyAsync(string application, string owner) =>
        RunAsync(
            ["migrate"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__AnewHr"] = application,
                ["ConnectionStrings__AnewHrMigrations"] = owner,
            });

    private static void ShouldHoldNoCredential(string output, params string[] passwords)
    {
        foreach (string password in passwords)
        {
            output.ShouldNotContain(password);
        }

        output.ShouldNotContain("Password=", Case.Insensitive);
    }

    [Fact]
    public async Task AC7_migrate_only_applies_and_exits_without_serving()
    {
        string connectionString = postgres.NewInstallation();

        Run run = await MigrateOnlyAsync(connectionString, TestIdentities.OwnerOf(connectionString));

        run.ExitCode.ShouldBe(0, run.Output);
        run.Output.ShouldContain("Database migrations and the application identity's rights are applied");
        run.Output.ShouldNotContain("Now listening");
        ShouldHoldNoCredential(run.Output, TestIdentities.OwnerPassword, TestIdentities.AppPassword);
        using (var client = new TcpClient())
        {
            await Should.ThrowAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, run.Port, Ct).AsTask());
        }

        // Applied: the product's identity uses the installation, the owner holds the history.
        (await TestIdentities.ReadAsync(connectionString, "SELECT count(*) FROM tenants")).ShouldBe(["0"]);
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(connectionString), "SELECT count(*) > 0 FROM \"__EFMigrationsHistory\"")).ShouldBe(["True"]);
    }

    [Fact]
    public async Task AC7_migrate_only_fails_with_a_clean_message_when_the_database_is_unreachable()
    {
        string password = TestIdentities.NewPassword();
        string unreachable = $"Host=127.0.0.1;Port=1;Database=anewhr;Username={TestIdentities.Owner};Password={password};Timeout=5";

        Run run = await MigrateOnlyAsync(TestIdentities.AppOf(unreachable), unreachable);

        run.ExitCode.ShouldBe(1, run.Output);
        run.Output.ShouldContain("Migrate-only run failed: NpgsqlException");
        ShouldHoldNoCredential(run.Output, password, TestIdentities.AppPassword);
    }

    [Fact]
    public async Task AC7_migrate_only_fails_with_a_clean_message_when_a_migration_fails()
    {
        // An owner identity that may not create the database: the migration itself fails.
        string connectionString = postgres.NewInstallation();
        string role = $"weak_owner_{Guid.NewGuid():N}"[..20];
        string password = TestIdentities.NewPassword();
        await TestIdentities.ExecuteAsync(postgres.AdminConnectionString, $"CREATE ROLE {role} LOGIN PASSWORD '{password}'");

        Run run = await MigrateOnlyAsync(connectionString, TestIdentities.As(connectionString, role, password));

        run.ExitCode.ShouldBe(1, run.Output);
        run.Output.ShouldContain("Migrate-only run failed: 42501: permission denied to create database");
        ShouldHoldNoCredential(run.Output, password, TestIdentities.AppPassword);
    }
}
