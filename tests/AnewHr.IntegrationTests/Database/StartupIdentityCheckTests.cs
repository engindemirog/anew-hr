using System.Net;
using System.Text.Json;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Services;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Spec 0012, AC-8 (ADR-0003, fail closed): the product refuses to start when its own database identity holds
/// more than data rights, naming the cause and no credential; with the database unreachable it starts degraded
/// as before (spec 0001, AC-2). Each case is a login of its own, made over-privileged in one way by the
/// container's administrator, on an installation the owner identity migrated.
/// </summary>
[Trait("Category", "Integration")]
public sealed class StartupIdentityCheckTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> InstalledAsync()
    {
        string connectionString = postgres.NewInstallation();
        await using var factory = new AnewHrApiFactory(connectionString, migrate: true);
        _ = factory.Services;
        return connectionString;
    }

    /// <summary>A new login on the installation with the given role attributes, then the given setup as administrator.</summary>
    private static async Task<(string ConnectionString, string Role, string Password)> LoginAsync(string installation, string attributes = "", string setup = "")
    {
        string role = $"case_{Guid.NewGuid():N}"[..20];
        string password = TestIdentities.NewPassword();
        string admin = TestIdentities.AdminOf(installation);
        await TestIdentities.ExecuteAsync(admin, $"CREATE ROLE {role} LOGIN {attributes} PASSWORD '{password}'");
        if (setup.Length > 0)
        {
            await TestIdentities.ExecuteAsync(admin, setup.Replace("{role}", role, StringComparison.Ordinal));
        }

        return (TestIdentities.As(installation, role, password), role, password);
    }

    private static DatabaseIdentityException Refused(AnewHrApiFactory factory)
    {
        Exception thrown = Should.Throw<Exception>(() => _ = factory.Services);
        for (Exception? current = thrown; current is not null; current = current.InnerException)
        {
            if (current is DatabaseIdentityException refused)
            {
                return refused;
            }
        }

        throw new ShouldAssertException($"The start was refused for another reason: {thrown.GetType().Name}");
    }

    private static void ShouldHoldNoCredential(string message, string password)
    {
        message.ShouldNotContain(password);
        message.ShouldNotContain(TestIdentities.OwnerPassword);
        message.ShouldNotContain(TestIdentities.AppPassword);
        message.ShouldNotContain(TestIdentities.AdminPassword);
        message.ShouldNotContain("Password", Case.Insensitive);
        message.ShouldNotContain("Host=", Case.Insensitive);
    }

    [Theory]
    [InlineData("CREATEDB", "", DatabaseIdentityCheck.CreateRoleOrDatabase)]
    [InlineData("CREATEROLE", "", DatabaseIdentityCheck.CreateRoleOrDatabase)]
    [InlineData("", "CREATE ROLE {role}_group NOLOGIN; GRANT {role}_group TO {role}", DatabaseIdentityCheck.MemberOfRole)]
    [InlineData("", "CREATE FUNCTION {role}_f() RETURNS int LANGUAGE sql AS 'SELECT 1'; ALTER FUNCTION {role}_f() OWNER TO {role}", DatabaseIdentityCheck.OwnsObjects)]
    [InlineData("", "GRANT CREATE ON SCHEMA public TO {role}", DatabaseIdentityCheck.CanCreateInSchema)]
    [InlineData("", "GRANT SELECT, UPDATE ON audit_log_entries TO {role}", DatabaseIdentityCheck.AppendOnlyWritable)]
    [InlineData("", "GRANT SELECT, DELETE ON user_change_records TO {role}", DatabaseIdentityCheck.AppendOnlyWritable)]
    [InlineData("", "GRANT UPDATE (action) ON audit_log_entries TO {role}", DatabaseIdentityCheck.AppendOnlyWritable)]
    [InlineData("", "GRANT REFERENCES ON positions TO {role}", DatabaseIdentityCheck.StructuralRights)]
    [InlineData("", "GRANT REFERENCES (id) ON positions TO {role}", DatabaseIdentityCheck.StructuralRights)]
    [InlineData("", "GRANT TRIGGER ON tenants TO {role}", DatabaseIdentityCheck.StructuralRights)]
    public async Task AC8_an_identity_with_one_right_too_many_is_refused_with_that_cause_alone(string attributes, string setup, string cause)
    {
        string installation = await InstalledAsync();
        (string connectionString, string role, string password) = await LoginAsync(installation, attributes, setup);
        await using var factory = new AnewHrApiFactory(connectionString);

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain($"'{role}'");
        refused.Message.ShouldContain($"({cause})");
        ShouldHoldNoCredential(refused.Message, password);
    }

    [Fact]
    public async Task AC8_a_truncate_right_on_an_append_only_table_is_refused()
    {
        string installation = await InstalledAsync();
        (string connectionString, _, string password) = await LoginAsync(installation, setup: "GRANT TRUNCATE ON audit_rationales TO {role}");
        await using var factory = new AnewHrApiFactory(connectionString);

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain(DatabaseIdentityCheck.AppendOnlyWritable);
        refused.Message.ShouldContain(DatabaseIdentityCheck.StructuralRights);
        ShouldHoldNoCredential(refused.Message, password);
    }

    [Fact]
    public async Task AC8_a_superuser_is_refused()
    {
        string installation = await InstalledAsync();
        (string connectionString, _, string password) = await LoginAsync(installation, "SUPERUSER");
        await using var factory = new AnewHrApiFactory(connectionString);

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain(DatabaseIdentityCheck.Superuser);
        ShouldHoldNoCredential(refused.Message, password);
    }

    [Fact]
    public async Task AC8_an_object_owner_is_refused()
    {
        string installation = await InstalledAsync();
        (string connectionString, _, string password) = await LoginAsync(installation, setup: "CREATE TABLE {role}_t (id int); ALTER TABLE {role}_t OWNER TO {role}");
        await using var factory = new AnewHrApiFactory(connectionString);

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain(DatabaseIdentityCheck.OwnsObjects);
        ShouldHoldNoCredential(refused.Message, password);
    }

    [Fact]
    public async Task AC8_the_owner_identity_pointed_back_as_the_application_is_refused()
    {
        // The misconfiguration B-35 is about: one connection string for both, the owner's.
        string installation = await InstalledAsync();
        string owner = TestIdentities.OwnerOf(installation);
        await using var factory = new AnewHrApiFactory(owner, migrationsConnectionString: owner);

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain($"'{TestIdentities.Owner}'");
        refused.Message.ShouldContain(DatabaseIdentityCheck.IsMigrationIdentity);
        refused.Message.ShouldContain(DatabaseIdentityCheck.OwnsObjects);
        ShouldHoldNoCredential(refused.Message, TestIdentities.OwnerPassword);
    }

    [Fact]
    public async Task AC8_the_owner_identity_is_refused_even_without_a_migration_setting()
    {
        string installation = await InstalledAsync();
        await using var factory = new AnewHrApiFactory(TestIdentities.OwnerOf(installation), migrationsConnectionString: "");

        DatabaseIdentityException refused = Refused(factory);

        refused.Message.ShouldContain(DatabaseIdentityCheck.OwnsObjects);
        ShouldHoldNoCredential(refused.Message, TestIdentities.OwnerPassword);
    }

    [Fact]
    public async Task AC8_the_application_identity_starts_and_its_check_is_logged()
    {
        string installation = await InstalledAsync();
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(installation, logs: logs);

        using HttpResponseMessage status = await factory.CreateClient().GetAsync("/api/v1/system/status", Ct);

        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        logs.Lines.ShouldContain(line => line.Contains($"Database identity check passed: '{TestIdentities.App}'"));
    }

    [Fact]
    public async Task AC8_with_the_database_unreachable_the_product_starts_degraded_and_skips_the_check()
    {
        string password = TestIdentities.NewPassword();
        string unreachable = $"Host=127.0.0.1;Port=1;Database=anewhr;Username=anewhr_app;Password={password};Timeout=15";
        var logs = new CapturingLoggerProvider();
        await using var factory = new AnewHrApiFactory(unreachable, logs: logs, migrationsConnectionString: "");

        using HttpResponseMessage status = await factory.CreateClient().GetAsync("/api/v1/system/status", Ct);

        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonElement body = JsonDocument.Parse(await status.Content.ReadAsStringAsync(Ct)).RootElement;
        body.GetProperty("status").GetString().ShouldBe("Degraded");
        body.GetProperty("database").GetString().ShouldBe("Unreachable");
        logs.Lines.ShouldContain(line => line.Contains("Database identity check skipped: the database is unreachable"));
        logs.Lines.ShouldAllBe(line => !line.Contains(password));
    }
}
