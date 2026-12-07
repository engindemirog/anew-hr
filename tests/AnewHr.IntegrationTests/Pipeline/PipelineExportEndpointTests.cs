using System.Net;
using System.Text;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.Pipeline;

/// <summary>
/// Spec 0021 through the API on PostgreSQL: the file (AC-1), what it never holds and how it is sent (AC-2), retention
/// and empty positions (AC-4), one audit entry per export (AC-5) and an added language's fallback (AC-7). Synthetic data
/// only (<c>.example.test</c>).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PipelineExportEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly string[] EnglishHeadings =
        ["Position", "Position title", "Application", "Stage", "Status", "Archive reason", "Applied on (UTC)", "In stage since (UTC)", "Archived on (UTC)"];

    private static readonly string[] TurkishHeadings =
        ["Pozisyon", "Pozisyon başlığı", "Başvuru", "Aşama", "Durum", "Arşivleme nedeni", "Başvuru tarihi (UTC)", "Aşamaya giriş tarihi (UTC)", "Arşivlenme tarihi (UTC)"];

    private static async Task<string> BusinessIdOfAsync(PipelineApi pipeline, string token, Guid position) =>
        (await pipeline.PipelineAsync(token, position)).Json.GetProperty("positionBusinessId").GetString()!;

    private static async Task<string> CandidateIdOfAsync(PipelineApi pipeline, string token, Guid application) =>
        (await pipeline.GetAsync(token, application)).Json.GetProperty("candidateBusinessId").GetString()!;

    /// <summary>
    /// An Open position with ten applications added one minute apart from 23:30 UTC on 15 June: one active in each stage
    /// (moved after midnight UTC) and one archived for each of the six reasons (after midnight too).
    /// </summary>
    private static async Task<(Guid Position, Guid[] Applications)> BoardAsync(PositionInstall install, PipelineApi pipeline)
    {
        install.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 15, 23, 30, 0, TimeSpan.Zero));
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        List<Guid> applications = [];
        for (int i = 0; i < 10; i++)
        {
            applications.Add(await pipeline.ApplicationAsync(sena, position, fullName: $"Person {i}", email: $"person{i}@example.test"));
            install.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        install.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 16, 0, 30, 0, TimeSpan.Zero));
        sena = await install.TokenAsync("sena@acme.test");
        await pipeline.MovedAsync(sena, applications[1], ApplicationStage.Interview);
        await pipeline.MovedAsync(sena, applications[2], ApplicationStage.Interview);
        await pipeline.MovedAsync(sena, applications[2], ApplicationStage.Offer);
        await pipeline.MovedAsync(sena, applications[3], ApplicationStage.Interview);
        await pipeline.MovedAsync(sena, applications[3], ApplicationStage.Offer);
        await pipeline.MovedAsync(sena, applications[3], ApplicationStage.Outcome);
        ArchiveReason[] reasons = Enum.GetValues<ArchiveReason>();
        for (int i = 0; i < reasons.Length; i++)
        {
            await pipeline.ArchivedAsync(sena, applications[4 + i], reasons[i]);
        }

        return (position, [.. applications]);
    }

    [Fact]
    public async Task AC1_HR_exports_every_stage_and_archive_reason_in_their_language_with_either_separator_from_an_Open_and_a_Closed_position()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        (Guid position, Guid[] applications) = await BoardAsync(install, pipeline);
        string sena = await install.TokenAsync("sena@acme.test");
        string positionId = await BusinessIdOfAsync(pipeline, sena, position);
        string[] candidates = [.. await Task.WhenAll(applications.Select(a => CandidateIdOfAsync(pipeline, sena, a)))];

        // An HR Specialist in English, Open, comma.
        ExportResult english = await export.ExportAsync(sena, position, "Comma");

        english.Status.ShouldBe(HttpStatusCode.OK, Encoding.UTF8.GetString(english.Body));
        english.FileName.ShouldBe($"{positionId}_2026-06-16.csv");
        english.Body[..3].ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        english.Text.ShouldEndWith("\r\n");
        english.Text.Split("\r\n").Length.ShouldBe(12);
        List<string[]> rows = english.ReadBack(',');
        rows[0].ShouldBe(EnglishHeadings);
        rows.Skip(1).Select(r => r[2]).ShouldBe(candidates, "oldest first, ids as stored without '#'");
        rows.ShouldAllBe(r => r.Length == 9);
        rows.Skip(1).ShouldAllBe(r => r[0] == positionId && r[1] == "Backend Developer" && r[6] == "2026-06-15", "added at 23:30–23:39 UTC: that UTC date");
        rows[1][3..9].ShouldBe(["Screening", "Active", "", "2026-06-15", "2026-06-15", ""]);
        rows[2][3..9].ShouldBe(["Interview", "Active", "", "2026-06-15", "2026-06-16", ""]);
        rows[3][3..5].ShouldBe(["Offer", "Active"]);
        rows[4][3..5].ShouldBe(["Outcome", "Active"]);
        rows.Skip(5).Select(r => (r[3], r[4], r[5], r[8])).ShouldBe(
        [
            ("Screening", "Archived", "Does not meet the criteria", "2026-06-16"),
            ("Screening", "Archived", "Candidate withdrew", "2026-06-16"),
            ("Screening", "Archived", "No response from the candidate", "2026-06-16"),
            ("Screening", "Archived", "Offer declined", "2026-06-16"),
            ("Screening", "Archived", "Position closed or filled", "2026-06-16"),
            ("Screening", "Archived", "Other", "2026-06-16"),
        ]);
        (english.Rows, english.LeftOut).ShouldBe((10, 0));

        // An HR Manager in Turkish, the position Closed, semicolon.
        string mert = await install.TokenAsync("mert@acme.test");
        (await install.Auth.SetMyLanguageAsync(mert, "tr")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Positions.ChangeStatusAsync(mert, position, "close", await install.Positions.VersionAsync(mert, position))).Status.ShouldBe(HttpStatusCode.OK);

        ExportResult turkish = await export.ExportAsync(mert, position, "Semicolon");

        turkish.Status.ShouldBe(HttpStatusCode.OK);
        turkish.Text.Split("\r\n")[0].ShouldBe(string.Join(';', TurkishHeadings));
        List<string[]> tr = turkish.ReadBack(';');
        tr.Skip(1).Select(r => r[2]).ShouldBe(candidates);
        tr[1][3..5].ShouldBe(["Ön değerlendirme", "Etkin"]);
        tr[2][3].ShouldBe("Mülakat");
        tr[3][3].ShouldBe("Teklif");
        tr[4][3].ShouldBe("Sonuç");
        tr.Skip(5).Select(r => (r[4], r[5])).ShouldBe(
        [
            ("Arşivlendi", "Kriterleri karşılamıyor"), ("Arşivlendi", "Aday çekildi"), ("Arşivlendi", "Adaydan yanıt yok"),
            ("Arşivlendi", "Teklif reddedildi"), ("Arşivlendi", "Pozisyon kapandı veya doldu"), ("Arşivlendi", "Diğer"),
        ]);
        tr.Skip(1).ShouldAllBe(r => r[0] == positionId && r[1] == "Backend Developer");
    }

    [Fact]
    public async Task AC2_the_file_holds_no_identity_CV_free_text_or_engine_output_and_is_sent_as_an_uncached_unsniffed_download()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();
        string sena = await install.TokenAsync("sena@acme.test");
        const string MoveNote = "Move-note-Xq9: the take-home showed the pipeline work.";
        const string BackRationale = "Back-rationale-Zk4: a second screening was agreed.";
        await install.Pipeline.MovedAsync(sena, ready.Application, ApplicationStage.Interview, MoveNote);
        await install.Pipeline.MovedAsync(sena, ready.Application, ApplicationStage.Screening, BackRationale);
        string positionId = await BusinessIdOfAsync(install.Pipeline, sena, ready.Position);
        string candidateId = await CandidateIdOfAsync(install.Pipeline, sena, ready.Application);
        install.Logs.Lines.Clear();

        ExportResult file = await new ExportApi(install.Positions).ExportAsync(sena, ready.Position);

        file.Status.ShouldBe(HttpStatusCode.OK);
        (file.ContentType, file.CacheControl, file.NoSniff, file.Disposition).ShouldBe(("text/csv; charset=utf-8", "no-store", "nosniff", "attachment"));
        string raw = Encoding.UTF8.GetString(file.Body);
        string[] texts =
        [
            SyntheticCvs.Oliver.FullName, .. SyntheticCvs.Oliver.FullName.Split(' '), SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone,
            MatchInstall.PipelinePassage, MatchInstall.SkillsPassage, MatchInstall.HistoryPassage, "Kafka",
            "Built a streaming pipeline with Kafka and Spark.", "About five years of data engineering are listed.", "Python is listed among the skills.",
            MoveNote, "Move-note-Xq9", BackRationale, "Back-rationale-Zk4", SummaryApi.HumanNote, SummaryApi.SenaNote, SummaryApi.HilalNote, SummaryApi.ReplacedNote,
            KitApi.FirstQuestion, KitApi.FirstListenFor, .. MatchInstall.Criteria,
        ];

        // In the file, engine output too: verdict names and an "n/m" summary (words that short appear in framework log lines, so not checked there).
        string[] secrets = [.. texts, "Uncertain", "NotMet", "Not met", "Met", "/3"];
        foreach (string secret in secrets)
        {
            raw.Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"the file holds {secret}");
        }

        List<string[]> rows = file.ReadBack(',');
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(r => r.Length == 9, "no column beyond the nine");
        rows[1][..3].ShouldBe([positionId, "Backend Developer", candidateId]);

        string[] lines = [.. install.Logs.Lines];
        lines.ShouldContain(l => l.Contains($"Applications of position {ready.Position} exported: 1 rows, 0 left out", StringComparison.Ordinal));
        foreach (string secret in texts.Append("Backend Developer"))
        {
            lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty($"no log line holds {secret}");
        }
    }

    [Fact]
    public async Task AC4_retention_ended_yesterday_is_left_out_and_counted_today_is_kept_and_empty_positions_give_the_heading_row_only()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid empty = await pipeline.OpenPositionAsync(sena);
        Guid onlyEnded = await pipeline.OpenPositionAsync(sena);
        // A retention end is set in the future; two days later one ends that day and the other ended the day before.
        string tomorrow = install.Clock.GetUtcNow().AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string inTwoDays = install.Clock.GetUtcNow().AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Guid endsToday = await pipeline.ApplicationAsync(sena, position, fullName: "Kept Person", email: "kept@example.test", retentionEndsOn: inTwoDays);
        Guid endedYesterday = await pipeline.ApplicationAsync(sena, position, fullName: "Left Person", email: "left@example.test", retentionEndsOn: tomorrow);
        await pipeline.ApplicationAsync(sena, onlyEnded, fullName: "Other Person", email: "other@example.test", retentionEndsOn: tomorrow);
        string kept = await CandidateIdOfAsync(pipeline, sena, endsToday);
        string left = await CandidateIdOfAsync(pipeline, sena, endedYesterday);
        install.Clock.Advance(TimeSpan.FromDays(2));
        sena = await install.TokenAsync("sena@acme.test");

        ExportResult file = await export.ExportAsync(sena, position);
        ExportResult none = await export.ExportAsync(sena, empty);
        ExportResult allLeftOut = await export.ExportAsync(sena, onlyEnded);

        file.Text.ShouldContain(kept);
        file.Text.ShouldNotContain(left);
        (file.Rows, file.LeftOut).ShouldBe((1, 1));
        (none.Status, none.Rows, none.LeftOut, none.ReadBack(',').Count).ShouldBe((HttpStatusCode.OK, 0, 0, 1));
        (allLeftOut.Status, allLeftOut.Rows, allLeftOut.LeftOut, allLeftOut.ReadBack(',').Count).ShouldBe((HttpStatusCode.OK, 0, 1, 1));
        (await export.EntriesAsync()).Select(e => (e.Entry.PositionId, e.Detail.RowsWritten, e.Detail.RowsLeftOut))
            .ShouldBe([((Guid?)position, (short)1, (short)1), ((Guid?)empty, (short)0, (short)0), ((Guid?)onlyEnded, (short)0, (short)1)]);
    }

    [Fact]
    public async Task AC5_each_export_appends_exactly_one_entry_with_actor_time_position_and_counts_and_nothing_else()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        await pipeline.ApplicationAsync(sena, position);
        await pipeline.ApplicationAsync(sena, position, fullName: "Second Person", email: "second@example.test");
        int before = await export.AllEntriesAsync();

        (await export.ExportAsync(sena, position)).Status.ShouldBe(HttpStatusCode.OK);
        (await export.ExportAsync(mert, position, "Semicolon")).Status.ShouldBe(HttpStatusCode.OK);

        (await export.AllEntriesAsync()).ShouldBe(before + 2);
        List<(AuditLogEntry Entry, AuditExportDetail Detail)> entries = await export.EntriesAsync();
        entries.Select(e => (e.Entry.Action, e.Entry.ActorUserId, e.Entry.TenantId, e.Entry.PositionId, e.Entry.At, e.Detail.RowsWritten, e.Detail.RowsLeftOut)).ShouldBe(
        [
            (AuditAction.ApplicationsExported, install.Specialist.Id, install.AcmeId, (Guid?)position, install.Clock.GetUtcNow(), (short)2, (short)0),
            (AuditAction.ApplicationsExported, install.Manager.Id, install.AcmeId, (Guid?)position, install.Clock.GetUtcNow(), (short)2, (short)0),
        ]);
        entries.ShouldAllBe(e => e.Entry.ApplicationId == null && e.Entry.CandidateId == null && e.Entry.CandidateBusinessId == null
            && e.Entry.FromStage == null && e.Entry.ToStage == null && e.Entry.ArchiveReason == null && e.Entry.MoveReason == null && e.Entry.BulkMoveId == null);
        entries.Select(e => e.Entry.Sequence).ShouldBeInOrder();
    }

    /// <summary>
    /// Plan 0021, fix round 1 (review L-3): the database refuses the export's audit detail to the application identity
    /// (its INSERT right revoked in this test's database only). The answer is a problem, never the file: no byte-order
    /// mark, no heading, no business id, no file name, no counts — and neither the entry nor its detail is kept.
    /// </summary>
    [Fact]
    public async Task AC5_when_the_entry_cannot_be_written_the_answer_is_a_problem_with_no_file_content_and_nothing_is_kept()
    {
        string database = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(database);
        var pipeline = new PipelineApi(install);
        var export = new ExportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid application = await pipeline.ApplicationAsync(sena, position);
        string positionId = await BusinessIdOfAsync(pipeline, sena, position);
        string candidateId = await CandidateIdOfAsync(pipeline, sena, application);
        int before = await export.AllEntriesAsync();
        await TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(database), $"REVOKE INSERT ON audit_export_details FROM {TestIdentities.App}");

        ExportResult refused = await export.ExportAsync(sena, position);

        refused.Status.ShouldBe(HttpStatusCode.InternalServerError);
        refused.ContentType.ShouldNotBeNull().ShouldStartWith("application/problem+json");
        (refused.FileName, refused.Disposition, refused.Rows, refused.LeftOut).ShouldBe((null, null, null, null));
        refused.Body.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }).ShouldBeFalse();
        string body = Encoding.UTF8.GetString(refused.Body);
        foreach (string held in new[] { EnglishHeadings[1], EnglishHeadings[6], positionId, candidateId })
        {
            body.ShouldNotContain(held, Case.Sensitive);
        }

        (await export.AllEntriesAsync()).ShouldBe(before);
        (await export.EntriesAsync()).ShouldBeEmpty();

        // With the right back, the same export is recorded and sent.
        await TestIdentities.ExecuteAsync(TestIdentities.OwnerOf(database), $"GRANT INSERT ON audit_export_details TO {TestIdentities.App}");
        ExportResult sent = await export.ExportAsync(sena, position);
        (sent.Status, sent.Rows).ShouldBe((HttpStatusCode.OK, 1));
        (await export.EntriesAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC7_an_added_language_partly_translated_falls_back_to_the_organizations_default_then_English_with_no_raw_key()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        string ada = await install.TokenAsync("ada@acme.test");
        foreach ((string tag, string name) in new[] { ("de", "Deutsch"), ("fr", "Français") })
        {
            (await install.Auth.AddLanguageAsync(ada, tag, name)).Status.ShouldBe(HttpStatusCode.OK);
        }

        (await install.Auth.SetTranslationAsync(ada, "de", "export.file.position", "Stelle")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Auth.SetTranslationAsync(ada, "de", "export.file.active", "Aktiv")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Auth.SetTranslationAsync(ada, "fr", "export.file.stage", "Étape")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Auth.SetTranslationAsync(ada, "fr", "export.file.active", "Actif")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Auth.SetTranslationAsync(ada, "fr", "applicationStage.Screening", "Présélection")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await install.Auth.MakeDefaultAsync(ada, "fr")).Status.ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        string sena = await install.TokenAsync("sena@acme.test");
        (await install.Auth.SetMyLanguageAsync(sena, "de")).Status.ShouldBe(HttpStatusCode.NoContent);
        Guid position = await pipeline.OpenPositionAsync(sena);
        await pipeline.ApplicationAsync(sena, position);

        ExportResult file = await new ExportApi(install).ExportAsync(sena, position);

        List<string[]> rows = file.ReadBack(',');
        rows[0].ShouldBe(["Stelle", "Position title", "Application", "Étape", "Status", "Archive reason", "Applied on (UTC)", "In stage since (UTC)", "Archived on (UTC)"]);
        rows[1][3..5].ShouldBe(["Présélection", "Aktiv"]);
        file.Text.ShouldNotContain("export.");
        file.Text.ShouldNotContain("applicationStage.");
    }
}
