using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Engine;

/// <summary>
/// Spec 0013, AC-8 on PostgreSQL: one entry per set-up change and engine call, none on a refusal; engine details are
/// append-only by the same trigger pattern as spec 0011's (named <c>audit_engine_details_append_only</c>, as spec
/// 0012 detects); the database refuses an engine entry naming an application and details of any other shape.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EngineAuditTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => EngineInstall.Ct;

    private static async Task<EngineInstall> WithEntriesAsync(string connectionString)
    {
        EngineInstall install = await EngineInstall.CreateAsync(connectionString);
        string ada = await install.TokenAsync();
        uint version = await install.SavedAsync(ada);
        (await install.TestAsync(ada, version)).Status.ShouldBe(System.Net.HttpStatusCode.OK);
        return install;
    }

    [Fact]
    public async Task AC8_each_entry_names_the_actor_the_organization_and_the_figures_only()
    {
        await using EngineInstall install = await WithEntriesAsync(postgres.NewInstallation());

        List<(AuditLogEntry Entry, AuditEngineDetail Detail)> entries = await install.EntriesAsync();

        entries.Select(e => e.Entry.Action).ShouldBe([AuditAction.EngineProviderSaved, AuditAction.EngineCalled]);
        entries.ShouldAllBe(e => e.Entry.TenantId == install.AcmeId && e.Entry.ApplicationId == null && e.Entry.CandidateBusinessId == null);
        (AuditLogEntry call, AuditEngineDetail detail) = entries[1];
        call.At.ShouldBe(install.Clock.GetUtcNow());
        (detail.Provider, detail.Model, detail.Purpose, detail.Outcome, detail.Attempts).ShouldBe(
            ((EngineProvider?)EngineProvider.Anthropic, "claude-opus-5-5", (EnginePurpose?)EnginePurpose.ConnectionTest, (EngineOutcome?)EngineOutcome.Succeeded, (short?)1));
        detail.EngineVersion.ShouldNotBeNull().ShouldEndWith("/connection-test-1");
    }

    [Theory]
    [InlineData("UPDATE audit_engine_details SET model = 'claude-sonnet-5-5'")]
    [InlineData("DELETE FROM audit_engine_details")]
    [InlineData("TRUNCATE audit_engine_details")]
    public async Task AC8_the_database_refuses_to_change_or_remove_engine_details(string statement)
    {
        await using EngineInstall install = await WithEntriesAsync(postgres.NewInstallation());

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => TestTenants.QueryAsync(install.Factory, c => c.Database.ExecuteSqlRawAsync(statement, Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        refused.MessageText.ShouldBe("audit_engine_details is append-only");
        (await install.EntriesAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC8_the_append_only_trigger_follows_spec_0011_s_naming()
    {
        await using EngineInstall install = await EngineInstall.CreateAsync(postgres.NewInstallation());

        List<string> triggers = await TestTenants.QueryAsync(install.Factory, c => c.Database
            .SqlQueryRaw<string>("SELECT tgname AS \"Value\" FROM pg_trigger WHERE tgrelid = 'audit_engine_details'::regclass AND NOT tgisinternal ORDER BY tgname")
            .ToListAsync(Ct));

        triggers.ShouldBe(["audit_engine_details_append_only", "audit_engine_details_no_truncate"]);
    }

    [Fact]
    public async Task AC8_the_database_refuses_an_engine_entry_naming_an_application_and_details_of_another_shape()
    {
        await using EngineInstall install = await WithEntriesAsync(postgres.NewInstallation());
        Guid tenant = install.AcmeId;
        Guid actor = (await install.EntriesAsync())[0].Entry.ActorUserId;
        string[] statements =
        [
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, application_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'EngineCalled', now(), '{Guid.CreateVersion7()}')",
            $"INSERT INTO audit_engine_details (audit_entry_id, tenant_id, provider, model) VALUES ((SELECT id FROM audit_log_entries ORDER BY sequence DESC LIMIT 1), '{tenant}', 'Anthropic', 'Ayşe Yılmaz')",
            $"INSERT INTO audit_engine_details (audit_entry_id, tenant_id, provider, model, purpose, engine_version, outcome, attempts, duration_ms) VALUES ((SELECT id FROM audit_log_entries ORDER BY sequence DESC LIMIT 1), '{tenant}', 'Anthropic', 'claude-opus-5-5', 'ConnectionTest', 'a prompt text', 'Succeeded', 1, 1)",
        ];

        foreach (string statement in statements)
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => TestTenants.QueryAsync(install.Factory, c => c.Database.ExecuteSqlRawAsync(statement, Ct)));
            refused.SqlState.ShouldBeOneOf(PostgresErrorCodes.CheckViolation, PostgresErrorCodes.ForeignKeyViolation, PostgresErrorCodes.UniqueViolation);
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, statement);
        }

        (await install.EntriesAsync()).Count.ShouldBe(2);
    }
}
