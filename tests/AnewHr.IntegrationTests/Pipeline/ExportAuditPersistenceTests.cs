using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0021, AC-5 on PostgreSQL, by itself: an export entry and its counts are stored through the audit log port; the
/// database holds an export entry to a position and nothing of an application, the counts to the board's limit, and
/// both rows to append-only (the owner's trigger; the application identity's rights are AppIdentityRightsTests').
/// </summary>
[Trait("Category", "Integration")]
public sealed class ExportAuditPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Position> PositionAsync(PersistenceBed bed)
    {
        Position position = Position.Create(Guid.CreateVersion7(), bed.Administrator.TenantId, 2026, 1, "Backend Developer", "Engineering", null, "We are hiring.", bed.Administrator.Id, Now);
        position.Open(Now);
        await bed.StoreAsync(position);
        return position;
    }

    private static async Task<AuditLogEntry> AppendAsync(PersistenceBed bed, Guid positionId, int written, int leftOut)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AuditLogEntry entry = AuditLogEntry.ForExport(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, positionId, Now);
        scope.ServiceProvider.GetRequiredService<IAuditLog>().Append(entry, new AuditExportDetail(entry, written, leftOut));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        return entry;
    }

    [Fact]
    public async Task AC5_an_export_entry_and_its_counts_are_stored_through_the_port()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);

        AuditLogEntry entry = await AppendAsync(bed, position.Id, 3, 2);

        var stored = await bed.ReadAsync(c => (from e in c.AuditLogEntries.AsNoTracking()
                                               join d in c.AuditExportDetails.AsNoTracking() on e.Id equals d.AuditEntryId
                                               select new { e.Id, e.Action, e.PositionId, e.ApplicationId, e.CandidateBusinessId, d.RowsWritten, d.RowsLeftOut }).SingleAsync(Ct));
        stored.ShouldBe(new { entry.Id, Action = AuditAction.ApplicationsExported, PositionId = (Guid?)position.Id, ApplicationId = (Guid?)null, CandidateBusinessId = (string?)null, RowsWritten = (short)3, RowsLeftOut = (short)2 });
    }

    [Fact]
    public async Task AC5_the_port_refuses_export_details_of_another_entry()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        using IServiceScope scope = bed.Services.CreateScope();
        AuditLogEntry one = AuditLogEntry.ForExport(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, position.Id, Now);
        AuditLogEntry other = AuditLogEntry.ForExport(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, position.Id, Now);

        Should.Throw<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<IAuditLog>().Append(one, new AuditExportDetail(other, 1, 0)));
    }

    [Fact]
    public async Task AC5_the_database_refuses_an_export_entry_of_another_shape_and_counts_beyond_the_boards_limit()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        await AppendAsync(bed, position.Id, 1, 0);
        Guid tenant = bed.Administrator.TenantId;
        Guid actor = bed.Administrator.Id;
        string Export(string columns, string values) =>
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at{columns}) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'ApplicationsExported', now(){values})";
        string Detail(int written, int leftOut) =>
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, position_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'ApplicationsExported', now(), '{position.Id}');"
            + $" INSERT INTO audit_export_details (audit_entry_id, tenant_id, rows_written, rows_left_out) VALUES ((SELECT id FROM audit_log_entries ORDER BY sequence DESC LIMIT 1), '{tenant}', {written}, {leftOut})";
        string[] statements =
        [
            Export(string.Empty, string.Empty),
            Export(", position_id, candidate_business_id", $", '{position.Id}', 'A-0001'"),
            Export(", position_id, application_id", $", '{position.Id}', '{Guid.CreateVersion7()}'"),
            Export(", position_id, from_stage, to_stage", $", '{position.Id}', 'Screening', 'Screening'"),
            Export(", position_id, archive_reason", $", '{position.Id}', 'Other'"),
            Export(", position_id, move_reason", $", '{position.Id}', 'Other'"),
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, position_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'EngineCalled', now(), '{position.Id}')",
            Detail(501, 0),
            Detail(0, 501),
            Detail(-1, 0),
            Detail(400, 101),
        ];

        foreach (string statement in statements)
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(statement));
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, statement);
        }

        // The export of the shape the domain makes is accepted as written by the owner too.
        await bed.AsOwnerAsync(Detail(500, 0));
        (await bed.ReadAsync(c => c.AuditExportDetails.CountAsync(Ct))).ShouldBe(2);
        (await bed.ReadAsync(c => c.AuditLogEntries.CountAsync(e => e.Action == AuditAction.ApplicationsExported, Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task AC5_the_entry_and_its_counts_cannot_be_changed_or_removed_even_by_the_owner()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        AuditLogEntry entry = await AppendAsync(bed, position.Id, 4, 1);

        foreach ((string sql, string table) in new[]
                 {
                     ($"UPDATE audit_export_details SET rows_written = 0 WHERE audit_entry_id = '{entry.Id}'", "audit_export_details"),
                     ($"DELETE FROM audit_export_details WHERE audit_entry_id = '{entry.Id}'", "audit_export_details"),
                     ("TRUNCATE audit_export_details", "audit_export_details"),
                     ($"UPDATE audit_log_entries SET position_id = NULL WHERE id = '{entry.Id}'", "audit_log_entries"),
                     ($"DELETE FROM audit_log_entries WHERE id = '{entry.Id}'", "audit_log_entries"),
                 })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(sql));
            refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
            refused.MessageText.ShouldBe($"{table} is append-only", sql);
        }

        (await bed.ReadAsync(c => c.AuditExportDetails.AsNoTracking().Select(d => new { d.RowsWritten, d.RowsLeftOut }).SingleAsync(Ct))).ShouldBe(new { RowsWritten = (short)4, RowsLeftOut = (short)1 });
    }

    [Fact]
    public async Task AC5_the_append_only_triggers_follow_spec_0011_s_naming()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());

        (await TestIdentities.ReadAsync(
                TestIdentities.OwnerOf(bed.ConnectionString),
                "SELECT tgname FROM pg_trigger WHERE tgrelid = 'audit_export_details'::regclass AND NOT tgisinternal ORDER BY tgname"))
            .ShouldBe(["audit_export_details_append_only", "audit_export_details_no_truncate"]);
    }
}
