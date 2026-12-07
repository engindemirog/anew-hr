using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Integration;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Plan 0023, A-5 (ADR-0002): the IntegrationKeys migration goes up, down and up again on a database holding audit
/// entries of every action and integration keys with records; going down takes only its own three tables and leaves
/// every audit entry as it was.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IntegrationKeysMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Previous = "20261206195107_CandidateImport";

    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Nobody : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }

    private static async Task MigrateAsOwnerAsync(string connectionString, string? target)
    {
        DbContextOptions<AnewHrDbContext> options = new DbContextOptionsBuilder<AnewHrDbContext>()
            .UseNpgsql(TestIdentities.OwnerOf(connectionString)).UseSnakeCaseNamingConvention().Options;
        await using var context = new AnewHrDbContext(options, new Nobody());
        await context.GetService<IMigrator>().MigrateAsync(target, Ct);
    }

    private static Task<List<string>> AuditAsync(string connectionString) =>
        TestIdentities.ReadAsync(TestIdentities.OwnerOf(connectionString), "SELECT id::text || ' ' || action FROM audit_log_entries ORDER BY sequence");

    private static Task<List<string>> IntegrationTablesAsync(string connectionString) =>
        TestIdentities.ReadAsync(TestIdentities.OwnerOf(connectionString), "SELECT relname FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relname LIKE 'integration%' ORDER BY relname");

    [Fact]
    public async Task A5_up_down_up_with_audit_entries_of_every_action_and_keys_with_records()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position open = Position.Create(Guid.CreateVersion7(), admin.TenantId, 2026, 1, "Open position", "Engineering", null, "We are hiring.", admin.Id, Now);
        open.Open(Now);
        var application = JobApplication.Create(Guid.CreateVersion7(), admin.TenantId, candidate.Id, open.Id, admin.Id, Now);
        await bed.StoreAsync(candidate, open, application);
        await bed.StoreAsync(AuditLogEntry.ForApplication(Guid.CreateVersion7(), admin.Id, application, candidate.BusinessId, application.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, Now)));
        await bed.StoreAsync(AuditLogEntry.ForApplication(Guid.CreateVersion7(), admin.Id, application, candidate.BusinessId, application.Archive(ArchiveReason.CandidateWithdrew, Now)));
        await bed.StoreAsync(AuditLogEntry.ForApplication(Guid.CreateVersion7(), admin.Id, application, candidate.BusinessId, application.Restore(Now)));
        foreach (AuditAction action in Enum.GetValues<AuditAction>().Where(a => a.IsEngineAction()))
        {
            await bed.StoreAsync(AuditLogEntry.ForEngine(Guid.CreateVersion7(), admin.TenantId, admin.Id, action, Now));
        }

        await bed.StoreAsync(AuditLogEntry.ForExport(Guid.CreateVersion7(), admin.TenantId, admin.Id, open.Id, Now));
        await bed.StoreAsync(AuditLogEntry.ForImport(Guid.CreateVersion7(), admin.TenantId, admin.Id, open.Id, Now));
        (IntegrationKey key, _) = IntegrationKeyPersistenceTests.NewKey(admin);
        await bed.StoreAsync(key);
        await bed.StoreAsync(
            new IntegrationKeyChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, key.Id, IntegrationKeyChangeKind.Created, Now),
            new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Applications, open.Id, 1));
        List<string> audit = await AuditAsync(bed.ConnectionString);
        audit.Select(a => a.Split(' ')[1]).Distinct().ShouldBe(Enum.GetNames<AuditAction>(), ignoreOrder: true);

        await MigrateAsOwnerAsync(bed.ConnectionString, Previous);
        (await IntegrationTablesAsync(bed.ConnectionString)).ShouldBeEmpty();
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(bed.ConnectionString), "SELECT count(*) FROM pg_proc WHERE proname IN ('refuse_integration_record_rewrite', 'keep_integration_key')")).ShouldBe(["0"]);
        (await AuditAsync(bed.ConnectionString)).ShouldBe(audit);

        await MigrateAsOwnerAsync(bed.ConnectionString, null);
        (await IntegrationTablesAsync(bed.ConnectionString)).ShouldBe(["integration_call_records", "integration_key_change_records", "integration_keys"]);
        (await TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(bed.ConnectionString),
            "SELECT tgname FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE 'integration%' ORDER BY tgname"))
            .ShouldBe(["integration_call_records_append_only", "integration_call_records_no_truncate", "integration_key_change_records_append_only", "integration_key_change_records_no_truncate", "integration_keys_revocation_final"]);
        (await AuditAsync(bed.ConnectionString)).ShouldBe(audit);
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(bed.ConnectionString), "SELECT count(*) FROM integration_keys")).ShouldBe(["0"]);
    }
}
