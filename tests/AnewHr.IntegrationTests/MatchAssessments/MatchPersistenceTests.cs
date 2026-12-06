using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0016 on PostgreSQL, repository by repository (AC-4, AC-8, AC-9): the run claim's atomic statements, the cascade that
/// deletes a row's evidence with its CV while verdicts and human verdicts stay, and the evidence table that is never
/// updated — by the owner identity either.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Seeded(JobApplication Application, Candidate Candidate, CandidateCv Cv, MatchAssessment Assessment, Guid CriterionId);

    private static async Task<Seeded> SeedAsync(PersistenceBed bed)
    {
        User admin = bed.Administrator;
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position position = Position.Create(Guid.CreateVersion7(), admin.TenantId, 2026, 1, "Backend developer", "Engineering", null, "We are hiring.", admin.Id, Now);
        position.AddCriterion(Guid.CreateVersion7(), "5+ years of C#", CriterionType.Required, "CV", Now);
        position.Open(Now);
        var application = JobApplication.Create(Guid.CreateVersion7(), admin.TenantId, candidate.Id, position.Id, admin.Id, Now);
        CandidateCv cv = CandidateCv.Attach(Guid.CreateVersion7(), admin.TenantId, candidate.Id, CvFormat.Pdf, 100, 1, CvTextState.TextRead, CvArrival.Upload, admin.Id, Now, 1, [1, 2, 3], [4, 5, 6]);
        await bed.StoreAsync(candidate, position, application, cv);
        Guid criterionId = position.Criteria.Single().Id;
        var assessment = MatchAssessment.Create(Guid.CreateVersion7(), admin.TenantId, application.Id, cv.Id, position.CriteriaRevision, "claude-opus-5-5", "1.0.0/match-1", "en", admin.Id, Now);
        assessment.AddRow(criterionId, MatchVerdict.Met, 1, 0);
        await bed.StoreAsync(assessment, new MatchAssessmentEvidence(assessment.Id, admin.TenantId, criterionId, cv.Id, [9, 9, 9]));
        var verdict = new HumanVerdict(Guid.CreateVersion7(), admin.TenantId, assessment.Id, criterionId, MatchVerdict.NotMet, admin.Id, Now);
        await bed.StoreAsync(verdict, new HumanVerdictNote(verdict.Id, admin.TenantId, "Checked by a person."));
        return new Seeded(application, candidate, cv, assessment, criterionId);
    }

    private static async Task<T> WithRepositoryAsync<T>(PersistenceBed bed, Func<IMatchAssessmentRepository, Task<T>> work)
    {
        using IServiceScope scope = bed.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<IMatchAssessmentRepository>());
    }

    [Fact]
    public async Task AC4_a_claim_is_taken_once_until_released_or_stale_and_released_only_by_its_holder()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan life = TimeSpan.FromMinutes(8);

        (await WithRepositoryAsync(bed, r => r.TryClaimAsync(seeded.Application.Id, first, now, now - life, Ct))).ShouldBeTrue();
        (await WithRepositoryAsync(bed, r => r.TryClaimAsync(seeded.Application.Id, second, now.AddSeconds(5), now.AddSeconds(5) - life, Ct))).ShouldBeFalse("already running");
        await WithRepositoryAsync(bed, async r => { await r.ReleaseAsync(seeded.Application.Id, second, Ct); return true; });
        (await WithRepositoryAsync(bed, r => r.TryClaimAsync(seeded.Application.Id, second, now.AddSeconds(6), now.AddSeconds(6) - life, Ct))).ShouldBeFalse("only the holder releases");

        DateTimeOffset later = now + life + TimeSpan.FromSeconds(1);
        (await WithRepositoryAsync(bed, r => r.TryClaimAsync(seeded.Application.Id, third, later, later - life, Ct))).ShouldBeTrue("a stale claim is taken over");
        await WithRepositoryAsync(bed, async r => { await r.ReleaseAsync(seeded.Application.Id, third, Ct); return true; });
        (await bed.ReadAsync(c => c.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM match_assessment_runs").SingleAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task AC8_deleting_the_CV_deletes_its_evidence_in_the_same_statement_while_verdicts_and_human_verdicts_stay()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);

        // As the application identity, exactly as spec 0015's replace and remove delete the row.
        using (IServiceScope scope = bed.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICandidateCvRepository>().DeleteAsync(seeded.Cv.Id, Ct);
        }

        (await bed.ReadAsync(c => c.MatchAssessmentEvidence.CountAsync(Ct))).ShouldBe(0);
        (await bed.ReadAsync(c => c.MatchAssessments.CountAsync(Ct))).ShouldBe(1);
        (await bed.ReadAsync(c => c.MatchAssessmentRows.Select(r => r.EngineVerdict).SingleAsync(Ct))).ShouldBe(MatchVerdict.Met);
        (await bed.ReadAsync(c => c.HumanVerdicts.CountAsync(Ct))).ShouldBe(1);
        (await bed.ReadAsync(c => c.HumanVerdictNotes.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC9_evidence_is_never_updated_by_the_application_or_the_owner_identity()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        await SeedAsync(bed);

        foreach (string identity in new[] { connectionString, TestIdentities.OwnerOf(connectionString) })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(
                () => TestIdentities.ExecuteAsync(identity, "UPDATE match_assessment_evidence SET sealed = '\\x00'"));
            (refused.SqlState, refused.MessageText).ShouldBe((PostgresErrorCodes.InsufficientPrivilege, "match_assessment_evidence is never updated"));
        }

        (await bed.ReadAsync(c => c.MatchAssessmentEvidence.Select(e => e.Sealed).SingleAsync(Ct))).ShouldBe(new byte[] { 9, 9, 9 });
    }

    [Theory]
    [InlineData("match_assessments")]
    [InlineData("match_assessment_rows")]
    [InlineData("match_human_verdicts")]
    [InlineData("match_human_verdict_notes")]
    public async Task AC9_the_owner_identity_is_refused_UPDATE_and_DELETE_on_every_append_only_match_table_by_its_trigger(string table)
    {
        // VERIFY round 1, Info-2 (break B8): the trigger itself refuses, not only the trigger-name catalogue check.
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        await SeedAsync(bed);
        string owner = TestIdentities.OwnerOf(connectionString);

        foreach (string statement in new[] { $"UPDATE {table} SET tenant_id = tenant_id", $"DELETE FROM {table}" })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(owner, statement));
            (refused.SqlState, refused.MessageText).ShouldBe((PostgresErrorCodes.InsufficientPrivilege, $"{table} is append-only"), statement);
        }

        string count = "SELECT count(*)::int AS \"Value\" FROM " + table;
        (await bed.ReadAsync(c => c.Database.SqlQueryRaw<int>(count).SingleAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task AC6_the_newest_human_verdict_of_each_row_is_read_with_its_note()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);
        var newer = new HumanVerdict(Guid.CreateVersion7(), bed.Administrator.TenantId, seeded.Assessment.Id, seeded.CriterionId, MatchVerdict.Met, bed.Administrator.Id, Now.AddMinutes(1));
        await bed.StoreAsync(newer, new HumanVerdictNote(newer.Id, bed.Administrator.TenantId, "Second look, certificate shown."));

        IReadOnlyList<StoredHumanVerdict> read = await WithRepositoryAsync(bed, r => r.NewestHumanVerdictsAsync(seeded.Assessment.Id, Ct));

        read.ShouldHaveSingleItem().ShouldBe(new StoredHumanVerdict(seeded.CriterionId, MatchVerdict.Met, "Second look, certificate shown.", bed.Administrator.Id, Now.AddMinutes(1)));
    }

    [Fact]
    public async Task AC9_holds_are_taken_only_inside_a_transaction_and_answer_what_is_there()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());
        Seeded seeded = await SeedAsync(bed);

        await Should.ThrowAsync<InvalidOperationException>(() => WithRepositoryAsync(bed, r => r.HoldApplicationAsync(seeded.Application.Id, Ct)));
        using IServiceScope scope = bed.Services.CreateScope();
        IUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        IMatchAssessmentRepository repository = scope.ServiceProvider.GetRequiredService<IMatchAssessmentRepository>();
        (bool, Guid?, bool, bool) held = await unitOfWork.InTransactionAsync(
            async token => (await repository.HoldApplicationAsync(seeded.Application.Id, token), await repository.HoldCurrentCvAsync(seeded.Candidate.Id, token),
                await repository.HoldEvidenceAsync(seeded.Assessment.Id, seeded.CriterionId, token), await repository.HoldEvidenceAsync(seeded.Assessment.Id, Guid.NewGuid(), token)),
            Ct);

        held.ShouldBe((true, (Guid?)seeded.Cv.Id, true, false));
    }
}
