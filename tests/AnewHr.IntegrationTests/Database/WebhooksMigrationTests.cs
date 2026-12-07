using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Integration;
using AnewHr.IntegrationTests.Support;
using AnewHr.IntegrationTests.Webhooks;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Plan 0024 (ADR-0002): the Webhooks migration goes up, down and up again on a database holding audit entries of every
/// action, integration keys with their records and webhook rows of every table; going down takes only its own five tables,
/// function and index, and leaves every audit entry and integration record as it was.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebhooksMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Previous = "20261206231818_IntegrationKeys";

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

    private static Task<List<string>> KeptAsync(string connectionString) =>
        TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(connectionString),
            "SELECT 'audit ' || id::text || ' ' || action FROM audit_log_entries UNION ALL SELECT 'key ' || id::text FROM integration_key_change_records UNION ALL SELECT 'call ' || id::text FROM integration_call_records ORDER BY 1");

    private static Task<List<string>> WebhookObjectsAsync(string connectionString) =>
        TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(connectionString),
            """
            SELECT 'table ' || relname FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relname LIKE 'webhook%'
            UNION ALL SELECT 'trigger ' || tgname FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE 'webhook%'
            UNION ALL SELECT 'function ' || proname FROM pg_proc WHERE proname IN ('refuse_webhook_record_rewrite', 'refuse_webhook_row_delete')
            UNION ALL SELECT 'index ' || indexname FROM pg_indexes WHERE indexname IN ('ux_webhook_endpoints_active_name', 'ix_webhook_deliveries_held')
            ORDER BY 1
            """);

    [Fact]
    public async Task Migration_up_down_up_with_audit_entries_integration_records_and_webhook_rows()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        User admin = bed.Administrator;
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position open = Position.Create(Guid.CreateVersion7(), admin.TenantId, 2026, 1, "Open position", "Engineering", null, "We are hiring.", admin.Id, Now);
        open.Open(Now);
        var application = JobApplication.Create(Guid.CreateVersion7(), admin.TenantId, candidate.Id, open.Id, admin.Id, Now);
        await bed.StoreAsync(candidate, open, application);
        await bed.StoreAsync(AuditLogEntry.ForApplication(Guid.CreateVersion7(), admin.Id, application, candidate.BusinessId, application.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, Now)));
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
        WebhookEndpoint endpoint = WebhookPersistenceTests.NewEndpoint(admin);
        WebhookEvent webhookEvent = WebhookPersistenceTests.NewEvent(admin.TenantId);
        var delivery = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, webhookEvent.Id, endpoint.Id, Now);
        await bed.StoreAsync(endpoint, webhookEvent);
        await bed.StoreAsync(delivery);
        await bed.StoreAsync(
            new WebhookEndpointChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, endpoint.Id, WebhookEndpointChangeKind.Registered, Now),
            new WebhookAttemptRecord(Guid.CreateVersion7(), admin.TenantId, delivery.Id, endpoint.Id, Now, WebhookOutcome.Delivered, 204, 30));
        List<string> kept = await KeptAsync(bed.ConnectionString);
        kept.Count.ShouldBeGreaterThan(5);
        List<string> objects = await WebhookObjectsAsync(bed.ConnectionString);
        objects.ShouldBe(
        [
            "function refuse_webhook_record_rewrite", "function refuse_webhook_row_delete",
            "index ix_webhook_deliveries_held", "index ux_webhook_endpoints_active_name",
            "table webhook_attempt_records", "table webhook_deliveries", "table webhook_endpoint_change_records", "table webhook_endpoints", "table webhook_events",
            "trigger webhook_attempt_records_append_only", "trigger webhook_attempt_records_no_truncate", "trigger webhook_deliveries_no_delete",
            "trigger webhook_endpoint_change_records_append_only", "trigger webhook_endpoint_change_records_no_truncate",
            "trigger webhook_endpoints_no_delete", "trigger webhook_events_append_only", "trigger webhook_events_no_truncate",
        ]);

        await MigrateAsOwnerAsync(bed.ConnectionString, Previous);
        (await WebhookObjectsAsync(bed.ConnectionString)).ShouldBeEmpty();
        (await KeptAsync(bed.ConnectionString)).ShouldBe(kept);

        await MigrateAsOwnerAsync(bed.ConnectionString, null);
        (await WebhookObjectsAsync(bed.ConnectionString)).ShouldBe(objects);
        (await KeptAsync(bed.ConnectionString)).ShouldBe(kept);
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(bed.ConnectionString), "SELECT count(*) FROM webhook_endpoints")).ShouldBe(["0"]);
    }
}
