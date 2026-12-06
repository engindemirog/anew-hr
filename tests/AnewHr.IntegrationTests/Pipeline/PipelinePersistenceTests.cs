using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.Domain.Tenancy;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-5 and AC-8 at the repository level on PostgreSQL, each by itself: the application row lock and its
/// version, the append-only audit log and rationales, the order of entries written in one instant, the database's
/// checks, and the tenant filter (lessons of spec 0004, L-a and F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelinePersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;
    private static readonly TimeSpan Waits = TimeSpan.FromMilliseconds(750);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seeded(Candidate Candidate, Position Position, JobApplication Application);

    private static async Task<Seeded> SeedAsync(PersistenceBed bed, Guid? tenantId = null, int number = 1)
    {
        Guid tenant = tenantId ?? bed.Administrator.TenantId;
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, number, tenantId: tenant);
        Position position = Position.Create(Guid.CreateVersion7(), tenant, 2026, number, $"Position {number}", "Engineering", null, "We are hiring.", bed.Administrator.Id, Now);
        position.Open(Now);
        var application = JobApplication.Create(Guid.CreateVersion7(), tenant, candidate.Id, position.Id, bed.Administrator.Id, Now);
        await bed.StoreAsync(candidate, position, application);
        return new Seeded(candidate, position, application);
    }

    /// <summary>One step as the screen sends it (spec 0020): forward with the first reason of the target's list, back with none.</summary>
    internal static ApplicationDecision Step(JobApplication application, ApplicationStage to) =>
        application.Move(to, to > application.Stage && MoveReasons.For(to).Count > 0 ? MoveReasons.For(to)[0] : null, Now);

    /// <summary>An entry and its rationale for a decision on <paramref name="seeded"/>'s application (as stored rows, not through the write path).</summary>
    private static (AuditLogEntry, AuditRationale) Entry(PersistenceBed bed, Seeded seeded, ApplicationDecision decision, Guid? id = null, string rationale = "Rationale written by a person.")
    {
        AuditLogEntry entry = AuditLogEntry.ForApplication(id ?? Guid.CreateVersion7(), bed.Administrator.Id, seeded.Application, seeded.Candidate.BusinessId, decision);
        return (entry, new AuditRationale(entry.Id, entry.TenantId, rationale));
    }

    /// <summary>
    /// Each refusal comes from the trigger of the table the statement names (VERIFY round 1, Info-1): a TRUNCATE of
    /// the entries fires their own trigger first (PostgreSQL fires the named table's before the cascaded one's), so
    /// neither the rationales' trigger nor the foreign key can stand in for a missing one.
    /// </summary>
    [Theory]
    [InlineData("UPDATE audit_log_entries SET to_stage = 'Outcome'", "audit_log_entries")]
    [InlineData("DELETE FROM audit_log_entries", "audit_log_entries")]
    [InlineData("TRUNCATE audit_log_entries CASCADE", "audit_log_entries")]
    [InlineData("TRUNCATE ONLY audit_log_entries CASCADE", "audit_log_entries")]
    [InlineData("UPDATE audit_log_entries SET move_reason = 'Other'", "audit_log_entries")]
    [InlineData("UPDATE audit_log_entries SET bulk_move_id = gen_random_uuid()", "audit_log_entries")]
    [InlineData("UPDATE audit_rationales SET rationale = 'Rewritten after the fact'", "audit_rationales")]
    [InlineData("DELETE FROM audit_rationales", "audit_rationales")]
    [InlineData("TRUNCATE audit_rationales", "audit_rationales")]
    public async Task AC8_the_database_refuses_to_change_or_remove_an_entry_or_a_rationale(string statement, string table)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        (AuditLogEntry entry, AuditRationale rationale) = Entry(bed, seeded, Step(seeded.Application, ApplicationStage.Interview));
        await bed.StoreAsync(entry, rationale);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(statement));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        refused.MessageText.ShouldBe($"{table} is append-only");
        (await bed.ReadAsync(c => c.AuditLogEntries.CountAsync(Ct))).ShouldBe(1);
        (await bed.ReadAsync(c => c.AuditRationales.SingleAsync(Ct))).Text.ShouldBe("Rationale written by a person.");
    }

    [Fact]
    public async Task AC8_entries_written_in_the_same_instant_are_read_back_in_the_order_written()
    {
        // Ids are chosen against the writing order, so neither the id nor the time can be what orders them.
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        ApplicationStage[] moves = [ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Interview, ApplicationStage.Offer, ApplicationStage.Outcome];
        Guid[] ids = [.. Enumerable.Range(0, moves.Length).Select(i => new Guid($"{9 - i:00000000}-0000-0000-0000-000000000000"))];
        for (int i = 0; i < moves.Length; i++)
        {
            (AuditLogEntry entry, AuditRationale rationale) = Entry(bed, seeded, Step(seeded.Application, moves[i]), ids[i], $"Rationale number {i}.");
            await bed.StoreAsync(entry, rationale);
        }

        IReadOnlyList<StoredHistoryLine> history;
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            history = await scope.ServiceProvider.GetRequiredService<IPipelineRepository>().ListHistoryAsync(seeded.Application.Id, Ct);
        }


        history.Select(h => h.Rationale).ShouldBe([.. Enumerable.Range(0, moves.Length).Select(i => $"Rationale number {i}.")]);
        history.Select(h => h.ToStage).ShouldBe(moves);
        history.ShouldAllBe(h => h.At == Now);
        List<long> sequences = await bed.ReadAsync(c => c.AuditLogEntries.AsNoTracking().OrderBy(e => e.Sequence).Select(e => e.Sequence).ToListAsync(Ct));
        sequences.ShouldBe(sequences.Order().ToList());
        (await bed.ReadAsync(c => c.AuditLogEntries.AsNoTracking().OrderBy(e => e.Sequence).Select(e => e.Id).ToListAsync(Ct))).ShouldBe(ids);
    }

    [Fact]
    public async Task AC5_a_decision_saved_from_an_outdated_load_updates_no_row_and_is_changed_meanwhile()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        using IServiceScope stale = bed.Services.CreateScope();
        IPipelineRepository staleRepository = stale.ServiceProvider.GetRequiredService<IPipelineRepository>();
        PipelineApplication loaded = (await staleRepository.FindAsync(seeded.Application.Id, PositionScope.All, Ct)).ShouldNotBeNull();
        uint version = staleRepository.VersionOf(loaded.Application);

        // Someone else moves it meanwhile.
        using (IServiceScope other = bed.Services.CreateScope())
        {
            IPipelineRepository repository = other.ServiceProvider.GetRequiredService<IPipelineRepository>();
            PipelineApplication theirs = (await repository.FindAsync(seeded.Application.Id, PositionScope.All, Ct)).ShouldNotBeNull();
            Step(theirs.Application, ApplicationStage.Interview);
            await other.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            repository.VersionOf(theirs.Application).ShouldNotBe(version);
        }

        loaded.Application.Archive(ArchiveReason.Other, Now);
        (await Should.ThrowAsync<ConflictException>(() => stale.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct))).Code.ShouldBe(ConflictException.Concurrent);
        JobApplication stored = await bed.ReadAsync(c => c.Applications.AsNoTracking().SingleAsync(Ct));
        (stored.Stage, stored.IsArchived).ShouldBe((ApplicationStage.Interview, false));
    }

    [Fact]
    public async Task AC5_a_second_lock_on_the_same_application_waits_for_the_first_transaction()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Seeded seeded = await SeedAsync(bed);
        using IServiceScope first = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction held = await firstContext.Database.BeginTransactionAsync(Ct);
        await first.ServiceProvider.GetRequiredService<IPipelineRepository>().LockAsync(seeded.Application.Id, Ct);

        (await IsHeldAsync(connectionString, seeded.Application.Id)).ShouldBeTrue("the probe sees a held row");
        Task second = LockInOwnTransactionAsync(bed, seeded.Application.Id);
        await Task.WhenAny(second, Task.Delay(Waits, Ct));
        second.IsCompleted.ShouldBeFalse("the second lock waits for the first transaction");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);

        await held.CommitAsync(Ct);
        await second.WaitAsync(TimeSpan.FromSeconds(15), Ct);
    }

    [Fact]
    public async Task AC7_another_organizations_application_is_neither_found_locked_nor_its_entries_read()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Tenant globex = await TestTenants.AddTenantAsync(bed.Factory, "Globex");
        Seeded theirs = await SeedAsync(bed, globex.Id);
        (AuditLogEntry entry, AuditRationale rationale) = Entry(bed, theirs, Step(theirs.Application, ApplicationStage.Interview));
        await bed.StoreAsync(entry, rationale);

        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        IPipelineRepository repository = scope.ServiceProvider.GetRequiredService<IPipelineRepository>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        await repository.LockAsync(theirs.Application.Id, Ct);

        (await repository.FindAsync(theirs.Application.Id, PositionScope.All, Ct)).ShouldBeNull();
        (await repository.ListForPositionAsync(theirs.Position.Id, DateOnly.FromDateTime(Now.UtcDateTime), Ct)).ShouldBeEmpty();
        (await repository.ListHistoryAsync(theirs.Application.Id, Ct)).ShouldBeEmpty();
        (await context.AuditLogEntries.CountAsync(Ct)).ShouldBe(0);
        (await context.AuditRationales.CountAsync(Ct)).ShouldBe(0);
        (await IsHeldAsync(connectionString, theirs.Application.Id)).ShouldBeFalse("the lock wrote the tenant: nothing of Globex is held");
    }

    [Fact]
    public async Task AC8_a_rationale_of_spaces_and_a_name_in_place_of_the_business_id_are_refused_by_the_database()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        (AuditLogEntry entry, _) = Entry(bed, seeded, Step(seeded.Application, ApplicationStage.Interview));
        await bed.StoreAsync(entry);

        PostgresException blank = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO audit_rationales (audit_entry_id, tenant_id, rationale) VALUES ({entry.Id}, {entry.TenantId}, {"   short   "})", Ct)));
        blank.ConstraintName.ShouldBe("ck_audit_rationales_rationale");

        PostgresException named = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, application_id, candidate_id, candidate_business_id, position_id, from_stage, to_stage)
            VALUES ({Guid.CreateVersion7()}, {entry.TenantId}, {entry.ActorUserId}, 'ApplicationMoved', {Now}, {entry.ApplicationId}, {entry.CandidateId}, 'Candidate 1', {entry.PositionId}, 'Screening', 'Interview')
            """,
            Ct)));
        named.ConstraintName.ShouldBe("ck_audit_log_entries_candidate_business_id");

        PostgresException halfArchived = await Should.ThrowAsync<PostgresException>(() => bed.ReadAsync(c => c.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE applications SET archived_at = {Now} WHERE id = {seeded.Application.Id} AND tenant_id = {seeded.Application.TenantId}", Ct)));
        halfArchived.ConstraintName.ShouldBe("ck_applications_archived");
    }

    /// <summary>
    /// Spec 0020, AC-7: the database refuses a move reason that is not a code, one on an entry that is not a move, one
    /// of another stage's list or with a step back (plan amendment A-4), and a bulk reference without a move reason.
    /// </summary>
    [Theory]
    [InlineData("ApplicationMoved", "Screening", "Interview", null, "'Bogus'", null, "ck_audit_log_entries_move_reason")]
    [InlineData("ApplicationArchived", "Interview", "Interview", "'Other'", "'Other'", null, "ck_audit_log_entries_move_reason_action")]
    [InlineData("ApplicationRestored", "Interview", "Interview", null, "'MeetsMustHaves'", null, "ck_audit_log_entries_move_reason_action")]
    [InlineData("ApplicationMoved", "Screening", "Interview", null, "'OfferAccepted'", null, "ck_audit_log_entries_move_reason_stage")]
    [InlineData("ApplicationMoved", "Offer", "Interview", null, "'MeetsMustHaves'", null, "ck_audit_log_entries_move_reason_stage")]
    [InlineData("ApplicationMoved", "Outcome", "Offer", null, "'Other'", null, "ck_audit_log_entries_move_reason_stage")]
    [InlineData("ApplicationMoved", "Screening", "Offer", null, "'InterviewPositive'", null, "ck_audit_log_entries_move_reason_stage")]
    [InlineData("ApplicationMoved", "Interview", "Screening", null, "NULL", "gen_random_uuid()", "ck_audit_log_entries_bulk")]
    public async Task S0020_AC7_the_database_refuses_a_move_reason_off_its_forward_step_and_a_bulk_reference_without_one(
        string action, string from, string to, string? archiveReason, string moveReason, string? bulk, string constraint)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        JobApplication a = seeded.Application;

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => bed.AsOwnerAsync(
            $"""
            INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, application_id, candidate_id, candidate_business_id, position_id, from_stage, to_stage, archive_reason, move_reason, bulk_move_id)
            VALUES (gen_random_uuid(), '{a.TenantId}', '{bed.Administrator.Id}', '{action}', now(), '{a.Id}', '{a.CandidateId}', '{seeded.Candidate.BusinessId}', '{a.PositionId}', '{from}', '{to}', {archiveReason ?? "NULL"}, {moveReason}, {bulk ?? "NULL"})
            """));

        refused.ConstraintName.ShouldBe(constraint);
        (await bed.ReadAsync(c => c.AuditLogEntries.CountAsync(Ct))).ShouldBe(0);
    }

    [Theory]
    [InlineData("Screening", "Interview", "MeetsMustHaves")]
    [InlineData("Screening", "Interview", "PointsToClarify")]
    [InlineData("Interview", "Offer", "InterviewPositive")]
    [InlineData("Interview", "Offer", "ReferencesChecked")]
    [InlineData("Offer", "Outcome", "OfferAccepted")]
    [InlineData("Offer", "Outcome", "ProcessCompleted")]
    [InlineData("Offer", "Outcome", "Other")]
    public async Task S0020_AC1_each_reason_on_its_forward_step_is_accepted_with_and_without_a_bulk_reference(string from, string to, string reason)
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        JobApplication a = seeded.Application;
        foreach (string bulk in new[] { "NULL", "gen_random_uuid()" })
        {
            await bed.AsOwnerAsync(
                $"""
                INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, application_id, candidate_id, candidate_business_id, position_id, from_stage, to_stage, move_reason, bulk_move_id)
                VALUES (gen_random_uuid(), '{a.TenantId}', '{bed.Administrator.Id}', 'ApplicationMoved', now(), '{a.Id}', '{a.CandidateId}', '{seeded.Candidate.BusinessId}', '{a.PositionId}', '{from}', '{to}', '{reason}', {bulk})
                """);
        }

        MoveReason expected = Enum.Parse<MoveReason>(reason);
        (await bed.ReadAsync(c => c.AuditLogEntries.CountAsync(e => e.MoveReason == expected, Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task S0020_AC3_entries_written_before_spec_0020_read_back_unchanged_and_a_move_without_a_note_is_listed()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        JobApplication a = seeded.Application;
        Guid old = Guid.CreateVersion7();

        // A pre-0020 move, as spec 0011 wrote it: no reason, a rationale beside it.
        await bed.AsOwnerAsync(
            $"""
            INSERT INTO audit_log_entries (id, tenant_id, actor_user_id, action, at, application_id, candidate_id, candidate_business_id, position_id, from_stage, to_stage)
            VALUES ('{old}', '{a.TenantId}', '{bed.Administrator.Id}', 'ApplicationMoved', now(), '{a.Id}', '{a.CandidateId}', '{seeded.Candidate.BusinessId}', '{a.PositionId}', 'Screening', 'Interview');
            INSERT INTO audit_rationales (audit_entry_id, tenant_id, rationale) VALUES ('{old}', '{a.TenantId}', 'Written before reasons existed.');
            """);
        a.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, Now);
        AuditLogEntry noted = AuditLogEntry.ForApplication(Guid.CreateVersion7(), bed.Administrator.Id, a, seeded.Candidate.BusinessId, a.Move(ApplicationStage.Offer, MoveReason.InterviewPositive, Now));
        await bed.StoreAsync(noted);

        IReadOnlyList<StoredHistoryLine> history;
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            history = await scope.ServiceProvider.GetRequiredService<IPipelineRepository>().ListHistoryAsync(a.Id, Ct);
        }

        history.Select(h => (h.FromStage, h.ToStage, h.MoveReason, h.Rationale, h.BatchSize)).ShouldBe(
        [
            (ApplicationStage.Screening, ApplicationStage.Interview, null, "Written before reasons existed.", null),
            (ApplicationStage.Interview, ApplicationStage.Offer, MoveReason.InterviewPositive, null, null),
        ]);
        AuditLogEntry stored = await bed.ReadAsync(c => c.AuditLogEntries.AsNoTracking().SingleAsync(e => e.Id == old, Ct));
        (stored.MoveReason, stored.BulkMoveId).ShouldBe(((MoveReason?)null, (Guid?)null));
    }

    [Fact]
    public async Task S0020_AC6_a_bulk_lock_takes_the_rows_in_id_order_in_one_statement_and_waits_behind_a_held_one()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        Seeded one = await SeedAsync(bed, number: 1);
        Seeded two = await SeedAsync(bed, number: 2);
        Guid low = new[] { one.Application.Id, two.Application.Id }.Min();
        Guid high = new[] { one.Application.Id, two.Application.Id }.Max();

        // The higher id is held elsewhere; the batch asks for them high first.
        using IServiceScope first = bed.Services.CreateScope();
        AnewHrDbContext firstContext = first.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction held = await firstContext.Database.BeginTransactionAsync(Ct);
        await first.ServiceProvider.GetRequiredService<IPipelineRepository>().LockAsync(high, Ct);

        Task batch = LockManyInOwnTransactionAsync(bed, [high, low]);
        await Task.WhenAny(batch, Task.Delay(Waits, Ct));
        batch.IsCompleted.ShouldBeFalse("the batch waits for the held row");
        (await PositionPersistenceTests.LockWaitersAsync(connectionString)).ShouldBe(1);
        (await IsHeldAsync(connectionString, low)).ShouldBeTrue("the lower id was taken first, before the wait");

        await held.CommitAsync(Ct);
        await batch.WaitAsync(TimeSpan.FromSeconds(15), Ct);
    }

    [Fact]
    public async Task S0020_AC5_the_pipeline_list_carries_each_version_and_whether_the_retention_end_has_passed()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        DateOnly ends = seeded.Candidate.RetentionEndsOn;

        using IServiceScope scope = bed.Services.CreateScope();
        IPipelineRepository repository = scope.ServiceProvider.GetRequiredService<IPipelineRepository>();
        PipelineCardView onTheDay = (await repository.ListForPositionAsync(seeded.Position.Id, ends, Ct)).ShouldHaveSingleItem();
        PipelineCardView dayAfter = (await repository.ListForPositionAsync(seeded.Position.Id, ends.AddDays(1), Ct)).ShouldHaveSingleItem();
        PipelineApplication found = (await repository.FindAsync(seeded.Application.Id, PositionScope.All, Ct)).ShouldNotBeNull();

        (onTheDay.RetentionEnded, dayAfter.RetentionEnded).ShouldBe((false, true));
        onTheDay.Version.ShouldBe(repository.VersionOf(found.Application));
        onTheDay.Version.ShouldNotBe(0u);
    }

    private static async Task LockManyInOwnTransactionAsync(PersistenceBed bed, Guid[] applicationIds)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<IPipelineRepository>().LockManyAsync(applicationIds, Ct);
        await transaction.CommitAsync(Ct);
    }

    /// <summary>Whether another transaction holds the application row: a <c>NOWAIT</c> lock from a connection of its own fails then.</summary>
    private static async Task<bool> IsHeldAsync(string connectionString, Guid applicationId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT 1 FROM applications WHERE id = @id FOR UPDATE NOWAIT", connection, transaction);
        command.Parameters.AddWithValue("id", applicationId);
        try
        {
            await command.ExecuteScalarAsync(Ct);
            return false;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            return true;
        }
    }

    private static async Task LockInOwnTransactionAsync(PersistenceBed bed, Guid applicationId)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<IPipelineRepository>().LockAsync(applicationId, Ct);
        await transaction.CommitAsync(Ct);
    }
}
