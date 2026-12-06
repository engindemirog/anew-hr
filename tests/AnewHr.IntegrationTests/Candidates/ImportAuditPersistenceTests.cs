using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0022, AC-7 on PostgreSQL, by itself: an import entry and its count are stored through the audit log port; the
/// database holds an import entry to a position and nothing of an application, the count to 1–500, the records' import
/// reference to a creation and to an existing entry, and the new table to append-only (the owner's trigger; the
/// application identity's rights are AppIdentityRightsTests').
/// </summary>
[Trait("Category", "Integration")]
public sealed class ImportAuditPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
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

    /// <summary>An import of one candidate as the handler writes it: the entry and count, the candidate, its application and the two records naming the entry.</summary>
    private static async Task<(AuditLogEntry Entry, Candidate Candidate)> ImportOneAsync(PersistenceBed bed, Position position, int number = 1)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        Guid tenant = bed.Administrator.TenantId;
        Guid actor = bed.Administrator.Id;
        AuditLogEntry entry = AuditLogEntry.ForImport(Guid.CreateVersion7(), tenant, actor, position.Id, Now);
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, number);
        var application = JobApplication.Create(Guid.CreateVersion7(), tenant, candidate.Id, position.Id, actor, Now);
        services.GetRequiredService<IAuditLog>().Append(entry, new AuditImportDetail(entry, 1));
        services.GetRequiredService<ICandidateRepository>().Add(candidate);
        services.GetRequiredService<IApplicationRepository>().Add(application);
        services.GetRequiredService<ICandidateChangeLog>().Append(new CandidateChangeRecord(Guid.CreateVersion7(), tenant, actor, candidate.Id, CandidateChangeKind.Created, Now, null, candidate.ConsentStatus, entry.Id));
        services.GetRequiredService<IApplicationChangeLog>().Append(new ApplicationChangeRecord(Guid.CreateVersion7(), tenant, actor, application.Id, candidate.Id, position.Id, ApplicationChangeKind.Created, Now, ApplicationStage.Screening, entry.Id));
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        return (entry, candidate);
    }

    [Fact]
    public async Task AC7_an_import_entry_its_count_and_the_records_naming_it_are_stored_in_one_save()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);

        (AuditLogEntry entry, Candidate candidate) = await ImportOneAsync(bed, position);

        var stored = await bed.ReadAsync(c => (from e in c.AuditLogEntries.AsNoTracking()
                                               join d in c.AuditImportDetails.AsNoTracking() on e.Id equals d.AuditEntryId
                                               select new { e.Id, e.Action, e.PositionId, e.ApplicationId, e.CandidateBusinessId, d.CandidatesCreated }).SingleAsync(Ct));
        stored.ShouldBe(new { entry.Id, Action = AuditAction.CandidatesImported, PositionId = (Guid?)position.Id, ApplicationId = (Guid?)null, CandidateBusinessId = (string?)null, CandidatesCreated = (short)1 });
        (await bed.ReadAsync(c => c.CandidateChangeRecords.AsNoTracking().Where(r => r.CandidateId == candidate.Id).Select(r => r.ImportEntryId).SingleAsync(Ct))).ShouldBe(entry.Id);
        (await bed.ReadAsync(c => c.ApplicationChangeRecords.AsNoTracking().Where(r => r.CandidateId == candidate.Id).Select(r => r.ImportEntryId).SingleAsync(Ct))).ShouldBe(entry.Id);
        using IServiceScope scope = bed.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<ICandidateRepository>().CreatedByImportAsync(candidate.Id, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task AC7_the_port_refuses_import_details_of_another_entry()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        using IServiceScope scope = bed.Services.CreateScope();
        AuditLogEntry one = AuditLogEntry.ForImport(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, position.Id, Now);
        AuditLogEntry other = AuditLogEntry.ForImport(Guid.CreateVersion7(), bed.Administrator.TenantId, bed.Administrator.Id, position.Id, Now);

        Should.Throw<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<IAuditLog>().Append(one, new AuditImportDetail(other, 1)));
    }

    [Fact]
    public async Task AC7_the_database_refuses_an_import_entry_of_another_shape_a_count_outside_1_to_500_and_a_reference_on_a_consent_record()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        (AuditLogEntry entry, Candidate candidate) = await ImportOneAsync(bed, position);
        Guid tenant = bed.Administrator.TenantId;
        Guid actor = bed.Administrator.Id;
        string Import(string columns, string values) =>
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at{columns}) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'CandidatesImported', now(){values})";
        string Detail(int created) =>
            $"INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, position_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', 'CandidatesImported', now(), '{position.Id}');"
            + $" INSERT INTO audit_import_details (audit_entry_id, tenant_id, candidates_created) VALUES ((SELECT id FROM audit_log_entries ORDER BY sequence DESC LIMIT 1), '{tenant}', {created})";
        string[] checks =
        [
            Import(string.Empty, string.Empty),
            Import(", position_id, candidate_business_id", $", '{position.Id}', 'A-0001'"),
            Import(", position_id, application_id", $", '{position.Id}', '{Guid.CreateVersion7()}'"),
            Import(", position_id, from_stage, to_stage", $", '{position.Id}', 'Screening', 'Screening'"),
            Import(", position_id, archive_reason", $", '{position.Id}', 'Other'"),
            Import(", position_id, move_reason", $", '{position.Id}', 'Other'"),
            Detail(0),
            Detail(501),
            $"INSERT INTO candidate_change_records (id, tenant_id, actor_user_id, candidate_id, kind, at, old_consent_status, new_consent_status, import_entry_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', '{candidate.Id}', 'ConsentRecorded', now(), 'Given', 'Withdrawn', '{entry.Id}')",
        ];

        foreach (string statement in checks)
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(statement));
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, statement);
        }

        // A reference to an entry that does not exist is refused by its foreign key.
        PostgresException dangling = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(
            $"INSERT INTO candidate_change_records (id, tenant_id, actor_user_id, candidate_id, kind, at, new_consent_status, import_entry_id) VALUES ('{Guid.CreateVersion7()}', '{tenant}', '{actor}', '{candidate.Id}', 'Created', now(), 'Given', '{Guid.CreateVersion7()}')"));
        dangling.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        await bed.AsOwnerAsync(Detail(500));
        (await bed.ReadAsync(c => c.AuditImportDetails.CountAsync(Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task AC7_the_entry_its_count_and_the_records_cannot_be_changed_or_removed_even_by_the_owner()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Position position = await PositionAsync(bed);
        (AuditLogEntry entry, _) = await ImportOneAsync(bed, position);

        foreach ((string sql, string table) in new[]
                 {
                     ($"UPDATE audit_import_details SET candidates_created = 2 WHERE audit_entry_id = '{entry.Id}'", "audit_import_details"),
                     ($"DELETE FROM audit_import_details WHERE audit_entry_id = '{entry.Id}'", "audit_import_details"),
                     ("TRUNCATE audit_import_details", "audit_import_details"),
                     ($"UPDATE audit_log_entries SET position_id = NULL WHERE id = '{entry.Id}'", "audit_log_entries"),
                     ($"UPDATE candidate_change_records SET import_entry_id = NULL WHERE import_entry_id = '{entry.Id}'", "candidate_change_records"),
                     ($"DELETE FROM application_change_records WHERE import_entry_id = '{entry.Id}'", "application_change_records"),
                 })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(sql));
            refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
            refused.MessageText.ShouldBe($"{table} is append-only", sql);
        }
    }

    [Fact]
    public async Task AC7_the_append_only_triggers_follow_spec_0011_s_naming_and_the_match_indexes_exist()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());

        (await TestIdentities.ReadAsync(
                TestIdentities.OwnerOf(bed.ConnectionString),
                "SELECT tgname FROM pg_trigger WHERE tgrelid = 'audit_import_details'::regclass AND NOT tgisinternal ORDER BY tgname"))
            .ShouldBe(["audit_import_details_append_only", "audit_import_details_no_truncate"]);
        (await TestIdentities.ReadAsync(
                TestIdentities.OwnerOf(bed.ConnectionString),
                "SELECT indexname FROM pg_indexes WHERE tablename = 'candidates' AND indexname IN ('ix_candidates_tenant_lower_email', 'ix_candidates_tenant_phone_digits') ORDER BY indexname"))
            .ShouldBe(["ix_candidates_tenant_lower_email", "ix_candidates_tenant_phone_digits"]);
    }
}
