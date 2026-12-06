using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.IntegrationTests.Positions;
using AnewHr.IntegrationTests.Support;
using AnewHr.Persistence.Contexts;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AnewHr.IntegrationTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-6 under concurrency on PostgreSQL. Each race holds what the parallel requests contend for in a test
/// transaction, asserts they were seen waiting (the race was hit), and sits next to the deterministic tests of the same
/// rule (CvEndpointTests: a second upload, a stale replace; Known traps, spec 0004 L-a/F-1).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CvConcurrencyTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<int> AwaitWaitersAsync(string connectionString, int expected)
    {
        int seen = 0;
        for (int attempt = 0; attempt < 150 && seen < expected; attempt++)
        {
            seen = await PositionPersistenceTests.LockWaitersAsync(connectionString);
            if (seen < expected)
            {
                await Task.Delay(100, Ct);
            }
        }

        return seen;
    }

    [Fact]
    public async Task AC6_two_uploads_at_the_same_moment_leave_exactly_one_cv_and_one_uploaded_record()
    {
        // The test inserts a CV row for the candidate and keeps it uncommitted: both uploads pass the "no CV yet" check,
        // then wait on the one-CV-per-candidate key. The test rolls back: one upload takes the key, the other is refused.
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var cvs = new CvApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid candidate = await cvs.Candidates.RecordedAsync(sena);
        Task<CvResult> first, second;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO candidate_cvs (id, tenant_id, candidate_id, format, size_bytes, page_count, text_state, arrival, uploaded_by_user_id, uploaded_at, redaction_version, original_sealed, evidence_sealed)
                VALUES ({Guid.NewGuid()}, {install.AcmeId}, {candidate}, 'Pdf', 10, 1, 'NoTextFound', 'Upload', {install.Specialist.Id}, {PositionInstall.Start}, 1, {new byte[] { 1 }}, NULL)
                """,
                Ct);

            first = cvs.UploadAsync(sena, candidate, SyntheticCvs.TurkishPdf());
            second = cvs.UploadAsync(mert, candidate, SyntheticCvs.EnglishPdf());
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (first.IsCompleted || second.IsCompleted).ShouldBeFalse("both uploads wait on the held key");

            await held.RollbackAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both uploads were seen waiting");
        CvResult[] answers = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("cvs.already-exists");
        (await cvs.StoredAsync()).Count.ShouldBe(1);
        (await cvs.RecordsAsync()).Select(r => r.Kind).ShouldBe([CandidateCvRecordKind.Uploaded]);
    }

    [Fact]
    public async Task AC6_two_replaces_of_the_same_cv_at_the_same_moment_one_succeeds_the_other_is_changed_meanwhile()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);
        var cvs = new CvApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid candidate = await cvs.Candidates.RecordedAsync(sena);
        Guid cvId = await cvs.UploadedAsync(sena, candidate, SyntheticCvs.TurkishPdf());
        Task<CvResult> replace, remove;
        int waiters;

        using (IServiceScope scope = install.Factory.Services.CreateScope())
        {
            AnewHrDbContext context = scope.ServiceProvider.GetRequiredService<AnewHrDbContext>();
            await using IDbContextTransaction held = await context.Database.BeginTransactionAsync(Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM candidate_cvs WHERE id = {cvId} FOR UPDATE", Ct);

            replace = cvs.ReplaceAsync(sena, candidate, cvId, SyntheticCvs.TurkishDocx());
            remove = cvs.RemoveAsync(mert, candidate, cvId);
            waiters = await AwaitWaitersAsync(connectionString, 2);
            (replace.IsCompleted || remove.IsCompleted).ShouldBeFalse("both wait for the held CV row");

            await held.CommitAsync(Ct);
        }

        waiters.ShouldBe(2, "the race was hit: both were seen waiting on the CV row");
        CvResult[] answers = await Task.WhenAll(replace, remove).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        answers.Select(a => a.Status).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        answers.Single(a => a.Status == HttpStatusCode.Conflict).Code.ShouldBe("cvs.changed");
        (await cvs.RecordsAsync()).Count.ShouldBe(2);
        (await cvs.StoredAsync()).Count.ShouldBe(answers[0].Status == HttpStatusCode.OK ? 1 : 0);
    }
}
