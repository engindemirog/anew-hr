using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-1, AC-2, AC-5, AC-8, AC-9 at the repository level, each proven on PostgreSQL by itself
/// (Known traps: a race test is paired with a deterministic one): the number counter, the row version, the
/// tenant filter, the database checks and the append-only records holding no personal data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidatePersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Waits = TimeSpan.FromMilliseconds(750);

    internal static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    internal static readonly DateOnly Today = new(2026, 12, 5);

    internal static Candidate NewCandidate(PersistenceBed bed, int number, Guid? tenantId = null, ConsentStatus consent = ConsentStatus.Given) =>
        Candidate.Create(
            Guid.CreateVersion7(), tenantId ?? bed.Administrator.TenantId, number, $"Candidate {number}", $"c{number}@example.test", null, CandidateSource.Email,
            consent, consent == ConsentStatus.Given ? Today : null, Today.AddYears(1), bed.Administrator.Id, Now.AddMinutes(number));

    private static async Task<int> NextInOwnTransactionAsync(PersistenceBed bed, Guid tenantId, bool commit = true)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        int number = await scope.ServiceProvider.GetRequiredService<ICandidateNumberAllocator>().NextAsync(tenantId, Ct);
        if (commit)
        {
            await transaction.CommitAsync(Ct);
        }

        return number;
    }

    [Fact]
    public async Task AC1_numbers_start_at_one_per_organization_and_count_up_the_counter_row_carrying_its_tenant()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Guid acme = bed.Administrator.TenantId;
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");

        (await NextInOwnTransactionAsync(bed, acme)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme)).ShouldBe(2);
        (await NextInOwnTransactionAsync(bed, globex.Id)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme)).ShouldBe(3);

        // Raw SQL passes no query filter: each counter row carries the tenant it was written for (Known traps).
        List<(Guid TenantId, int LastNumber)> counters = [];
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("SELECT tenant_id, last_number FROM candidate_number_counters", connection);
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                counters.Add((reader.GetGuid(0), reader.GetInt32(1)));
            }
        }

        counters.OrderBy(r => r.TenantId == acme ? 0 : 1).ShouldBe([(acme, 3), (globex.Id, 1)]);
    }

    [Fact]
    public async Task AC2_a_rolled_back_recording_gives_its_number_back_and_a_number_is_only_taken_in_a_transaction()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Guid acme = bed.Administrator.TenantId;

        (await NextInOwnTransactionAsync(bed, acme, commit: false)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme)).ShouldBe(1);
        (await NextInOwnTransactionAsync(bed, acme, commit: false)).ShouldBe(2);
        (await NextInOwnTransactionAsync(bed, acme)).ShouldBe(2);

        using IServiceScope scope = bed.Services.CreateScope();
        await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ICandidateNumberAllocator>().NextAsync(acme, Ct));
    }

    [Fact]
    public async Task AC2_a_second_recorder_waits_for_the_counter_the_first_holds_then_takes_the_next_number()
    {
        // Deterministic: the first transaction took number 1 and holds the counter row; the second waits for it.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Guid acme = bed.Administrator.TenantId;
        using IServiceScope first = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        (await first.ServiceProvider.GetRequiredService<ICandidateNumberAllocator>().NextAsync(acme, Ct)).ShouldBe(1);

        Task<int> second = NextInOwnTransactionAsync(bed, acme);
        await Task.WhenAny(second, Task.Delay(Waits, Ct));
        second.IsCompleted.ShouldBeFalse("the second recorder must wait for the counter row the first holds");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);

        await firstTransaction.CommitAsync(Ct);
        (await second.WaitAsync(TimeSpan.FromSeconds(15), Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task AC2_the_business_id_is_unique_in_the_organization_behind_the_counter()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        await bed.StoreAsync(NewCandidate(bed, 1));
        await bed.StoreAsync(NewCandidate(bed, 1, tenantId: globex.Id)); // another organization: its own A-0001

        DbUpdateException collision = await Should.ThrowAsync<DbUpdateException>(() => bed.StoreAsync(NewCandidate(bed, 1)));

        collision.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Theory]
    [InlineData("UPDATE candidates SET email = NULL, phone = NULL", "ck_candidates_contact")]
    [InlineData("UPDATE candidates SET source = 'LinkedIn'", "ck_candidates_source")]
    [InlineData("UPDATE candidates SET consent_status = 'Revoked'", "ck_candidates_consent_status")]
    [InlineData("UPDATE candidates SET consent_date = NULL", "ck_candidates_consent_date")]
    [InlineData("UPDATE candidates SET consent_status = 'NotGiven'", "ck_candidates_consent_date")]
    public async Task AC3_the_database_refuses_a_candidate_that_breaks_the_rules_from_anywhere(string statement, string constraint)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        await bed.StoreAsync(NewCandidate(bed, 1));

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlRawAsync(statement, Ct)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
        refused.ConstraintName.ShouldBe(constraint);
    }

    [Fact]
    public async Task AC5_a_consent_change_based_on_an_older_version_changes_nothing_and_is_refused()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate stored = NewCandidate(bed, 1);
        await bed.StoreAsync(stored);

        using IServiceScope mine = bed.Services.CreateScope();
        ICandidateRepository myCandidates = mine.ServiceProvider.GetRequiredService<ICandidateRepository>();
        Candidate loaded = (await myCandidates.FindAsync(stored.Id, Ct))!;
        uint version = myCandidates.VersionOf(loaded);
        version.ShouldNotBe(0u);

        using (IServiceScope theirs = bed.Services.CreateScope())
        {
            ICandidateRepository theirCandidates = theirs.ServiceProvider.GetRequiredService<ICandidateRepository>();
            Candidate their = (await theirCandidates.FindAsync(stored.Id, Ct))!;
            their.RecordConsent(ConsentStatus.Withdrawn, Today);
            await theirs.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            theirCandidates.VersionOf(their).ShouldNotBe(version);
        }

        loaded.RecordConsent(ConsentStatus.Withdrawn, Today.AddDays(2)); // a later date than theirs: the domain allows it, the version does not
        (await Should.ThrowAsync<ConflictException>(() => mine.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct))).Code.ShouldBe(ConflictException.Concurrent);

        Candidate now = await bed.ReadAsync(c => c.Candidates.AsNoTracking().SingleAsync(x => x.Id == stored.Id, Ct));
        (now.ConsentStatus, now.ConsentDate).ShouldBe((ConsentStatus.Withdrawn, (DateOnly?)Today)); // the other change stays
    }

    [Fact]
    public async Task AC4_and_AC8_the_list_is_newest_first_and_another_organizations_candidate_is_neither_found_nor_listed()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Candidate first = NewCandidate(bed, 1);
        Candidate second = NewCandidate(bed, 2);
        Candidate theirs = NewCandidate(bed, 1, tenantId: globex.Id);
        await bed.StoreAsync(second, first, theirs);

        using IServiceScope scope = bed.Services.CreateScope();
        ICandidateRepository candidates = scope.ServiceProvider.GetRequiredService<ICandidateRepository>();
        (await candidates.ListAsync(Ct)).Select(c => c.Id).ShouldBe([second.Id, first.Id]);
        (await candidates.FindAsync(theirs.Id, Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData("UPDATE candidate_change_records SET kind = 'ConsentRecorded'")]
    [InlineData("DELETE FROM candidate_change_records")]
    [InlineData("TRUNCATE candidate_change_records")]
    public async Task AC9_the_database_refuses_to_change_or_remove_a_candidate_record(string statement)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Candidate candidate = NewCandidate(bed, 1);
        var record = new CandidateChangeRecord(Guid.CreateVersion7(), candidate.TenantId, bed.Administrator.Id, candidate.Id, CandidateChangeKind.Created, Now, null, ConsentStatus.Given);
        await bed.StoreAsync(candidate, record);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(statement));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        (await bed.ReadAsync(c => c.CandidateChangeRecords.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC9_personal_data_lives_in_the_candidates_name_e_mail_and_phone_columns_only()
    {
        // Every column of the new tables, by name and type: the records hold ids, kinds, statuses and times;
        // no other table holds a name, contact data or a candidate-given date (S3; plan 0010, Migration outline).
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Dictionary<string, List<string>> columns = [];
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(
                "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name IN ('candidates','applications','candidate_change_records','application_change_records','candidate_number_counters','audit_log_entries','audit_rationales') ORDER BY table_name, ordinal_position",
                connection);
            await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                (columns.TryGetValue(reader.GetString(0), out List<string>? list) ? list : columns[reader.GetString(0)] = []).Add(reader.GetString(1));
            }
        }

        // Spec 0022 adds the import entry a creation by import names: an id, no personal data.
        columns["candidate_change_records"].ShouldBe(["id", "tenant_id", "actor_user_id", "candidate_id", "kind", "at", "old_consent_status", "new_consent_status", "import_entry_id"], ignoreOrder: true);
        columns["application_change_records"].ShouldBe(["id", "tenant_id", "actor_user_id", "application_id", "candidate_id", "position_id", "kind", "at", "new_stage", "import_entry_id"], ignoreOrder: true);
        // Spec 0011 adds the archive reason (one of six codes) and two system times to an application, and the
        // audit log: ids, the business id, stages, the reason and its own time; the rationale in its own table.
        columns["applications"].ShouldBe(["id", "tenant_id", "candidate_id", "position_id", "stage", "masked", "applied_at", "created_by_user_id", "stage_changed_at", "archived_at", "archive_reason"], ignoreOrder: true);
        // Spec 0020 adds a forward move's reason code and a bulk move's shared reference: codes and an id, no free text.
        columns["audit_log_entries"].ShouldBe(["id", "sequence", "tenant_id", "actor_user_id", "action", "at", "application_id", "candidate_id", "candidate_business_id", "position_id", "from_stage", "to_stage", "archive_reason", "move_reason", "bulk_move_id"], ignoreOrder: true);
        columns["audit_rationales"].ShouldBe(["audit_entry_id", "tenant_id", "rationale"], ignoreOrder: true);
        columns["candidate_number_counters"].ShouldBe(["tenant_id", "last_number"], ignoreOrder: true);
        columns["candidates"].ShouldBe(
            ["id", "tenant_id", "business_id", "business_number", "full_name", "email", "phone", "source", "consent_status", "consent_date", "retention_ends_on", "created_at", "created_by_user_id"],
            ignoreOrder: true);
    }
}
