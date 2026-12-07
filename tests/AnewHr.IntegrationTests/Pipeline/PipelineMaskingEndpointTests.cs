using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0011, AC-8 and AC-9 through the API on PostgreSQL: no answer behind the pipeline, the application or a
/// decision holds a candidate's name, e-mail or phone, for any role; moving to Interview unmasks nothing; no log
/// line holds them or a rationale; and no audit entry holds free text or personal data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelineMaskingEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Name = "Zümrüt Gizlisoy";
    private const string Email = "zumrut.gizlisoy@private.test";
    private const string Phone = "+90 532 987 65 43";
    private const string Rationale = "Rationale-Kq7Wz: a decision about the work, never about the person.";

    private static readonly string[] Secrets = [Name, "Zümrüt", "Gizlisoy", Email, "private.test", Phone, "987 65 43", "5329876543"];

    private static void ShouldHoldNoPersonalData(string body, string what)
    {
        foreach (string secret in Secrets)
        {
            body.Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"{what} holds {secret}");
            System.Text.RegularExpressions.Regex.Unescape(body).Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"{what} holds {secret} (decoded)");
        }
    }

    [Fact]
    public async Task AC9_no_answer_of_the_pipeline_the_application_or_a_decision_holds_the_candidates_name_e_mail_or_phone_for_any_role()
    {
        var logs = new CapturingLoggerProvider();
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), logs);
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid id = await pipeline.ApplicationAsync(sena, position, fullName: Name, email: Email, phone: Phone);
        var answers = new List<(string What, ApiResult Answer)>();

        ApiResult moved = await pipeline.MoveAsync(sena, id, "Interview", await pipeline.VersionAsync(sena, id), Rationale);
        moved.Json.GetProperty("masked").GetBoolean().ShouldBeTrue("moving to Interview unmasks nothing");
        answers.Add(("move", moved));
        answers.Add(("refused move", await pipeline.MoveAsync(sena, id, "Outcome", await pipeline.VersionAsync(sena, id), Rationale)));
        answers.Add(("stale move", await pipeline.MoveAsync(sena, id, "Offer", 1, Rationale)));
        answers.Add(("invalid move", await pipeline.MoveAsync(sena, id, "Offer", 1, "short")));
        answers.Add(("archive", await pipeline.ArchiveAsync(mert, id, "Other", await pipeline.VersionAsync(mert, id), Rationale)));
        answers.Add(("restore", await pipeline.RestoreAsync(mert, id, await pipeline.VersionAsync(mert, id), Rationale)));
        foreach ((string who, string token) in new[] { ("HR Specialist", sena), ("HR Manager", mert), ("Hiring Manager", hilal) })
        {
            answers.Add(($"pipeline for {who}", await pipeline.PipelineAsync(token, position)));
            answers.Add(($"application for {who}", await pipeline.GetAsync(token, id)));
        }

        answers.Add(("hiring manager's refused move", await pipeline.MoveAsync(hilal, id, "Offer", 1, Rationale)));

        foreach ((string what, ApiResult answer) in answers)
        {
            ShouldHoldNoPersonalData(answer.Body, what);
        }

        answers.Single(a => a.What == "application for Hiring Manager").Answer.Json.GetProperty("candidateBusinessId").GetString().ShouldBe("A-0001");
        (await pipeline.StoredAsync(id)).Masked.ShouldBeTrue();

        string[] lines = [.. logs.Lines];
        lines.ShouldContain(l => l.Contains($"Application {id}: ApplicationMoved Screening -> Interview", StringComparison.Ordinal));
        lines.ShouldNotContain(l => l.Contains("A-0001", StringComparison.Ordinal), "the internal id, never the business id (plan 0024, fix round 1)");
        foreach (string secret in Secrets.Append("Rationale-Kq7Wz"))
        {
            lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty($"no log line holds {secret}");
        }
    }

    [Fact]
    public async Task AC8_an_audit_entry_holds_ids_the_business_id_stages_and_reason_only_and_its_rationale_lives_apart()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid id = await pipeline.ApplicationAsync(sena, position, fullName: Name, email: Email, phone: Phone);
        await pipeline.MovedAsync(sena, id, ApplicationStage.Interview, Rationale);
        await pipeline.ArchivedAsync(sena, id, ArchiveReason.CandidateWithdrew, Rationale);

        List<AuditLogEntry> entries = await pipeline.EntriesAsync();
        JobApplication application = await pipeline.StoredAsync(id);

        entries.Count.ShouldBe(2);
        entries.ShouldAllBe(e => e.ApplicationId == id && e.CandidateId == application.CandidateId && e.PositionId == position && e.CandidateBusinessId == "A-0001" && e.TenantId == install.AcmeId && e.ActorUserId == install.Specialist.Id);
        (entries[1].Action, entries[1].FromStage, entries[1].ToStage, entries[1].ArchiveReason).ShouldBe((AuditAction.ApplicationArchived, ApplicationStage.Interview, ApplicationStage.Interview, (ArchiveReason?)ArchiveReason.CandidateWithdrew));

        // The rows as PostgreSQL holds them: no column of an entry holds the rationale or any personal data.
        string rows = await TestTenants.QueryAsync(install.Factory, c => c.Database
            .SqlQueryRaw<string>("SELECT string_agg(row_to_json(e)::text, ' ') AS \"Value\" FROM audit_log_entries e")
            .SingleAsync(TestContext.Current.CancellationToken));
        ShouldHoldNoPersonalData(rows, "the audit log");
        rows.ShouldNotContain("Rationale-Kq7Wz");
        (await pipeline.RationalesAsync()).Select(r => r.Text).ShouldBe([Rationale, Rationale]);
        (await pipeline.RationalesAsync()).Select(r => r.AuditEntryId).ShouldBe(entries.Select(e => e.Id), ignoreOrder: true);
    }

    [Fact]
    public async Task AC8_a_refused_decision_appends_no_entry_and_no_rationale()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await pipeline.ApplicationAsync(sena, await pipeline.OpenPositionAsync(sena));

        (await pipeline.MoveAsync(sena, id, "Offer", await pipeline.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.Conflict);
        (await pipeline.RestoreAsync(sena, id, await pipeline.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.Conflict);
        (await pipeline.ArchiveAsync(sena, id, "Other", 7)).Status.ShouldBe(HttpStatusCode.Conflict);

        (await pipeline.EntriesAsync()).ShouldBeEmpty();
        (await pipeline.RationalesAsync()).ShouldBeEmpty();
    }
}
