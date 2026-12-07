using System.Net;
using System.Text;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.CandidateCvs;

/// <summary>
/// Spec 0015 through the API on PostgreSQL, the product connected as spec 0012's application identity: upload, download,
/// masked text, refusals, replace and remove, the access matrix, what a Hiring Manager sees, encryption at rest, the
/// records and the logs.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CvEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Bed(PositionInstall Install, CvApi Cvs, string Sena, string Mert, CapturingLoggerProvider Logs, string ConnectionString) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Install.DisposeAsync();
    }

    private async Task<Bed> InstallAsync()
    {
        var logs = new CapturingLoggerProvider();
        string connectionString = postgres.NewInstallation();
        PositionInstall install = await PositionInstall.CreateAsync(connectionString, logs);
        return new Bed(install, new CvApi(install), await install.TokenAsync("sena@acme.test"), await install.TokenAsync("mert@acme.test"), logs, connectionString);
    }

    private static string Iso(DateOnly date) => CandidateApi.Iso(date);

    // ---- AC-1, AC-5 ----

    [Fact]
    public async Task AC1_AC5_HR_uploads_pdf_and_docx_for_every_consent_state_downloads_them_identical_and_reads_the_masked_text()
    {
        await using Bed bed = await InstallAsync();
        (string Token, string Consent, byte[] File, CvFormat Format, int? Pages)[] cases =
        [
            (bed.Sena, "Given", SyntheticCvs.EnglishPdf(), CvFormat.Pdf, 1),
            (bed.Sena, "NotGiven", SyntheticCvs.TurkishPdf(), CvFormat.Pdf, 2),
            (bed.Mert, "Withdrawn", SyntheticCvs.TurkishDocx(), CvFormat.Docx, null),
        ];

        foreach ((string token, string consent, byte[] file, CvFormat format, int? pages) in cases)
        {
            Guid candidate = await bed.Cvs.Candidates.RecordedAsync(token, consentStatus: consent == "NotGiven" ? consent : "Given");
            if (consent == "Withdrawn")
            {
                ApiResult withdrawn = await bed.Cvs.Candidates.ConsentAsync(token, candidate, "Withdrawn", Iso(bed.Cvs.Candidates.Today), await bed.Cvs.Candidates.VersionAsync(token, candidate));
                withdrawn.Status.ShouldBe(HttpStatusCode.OK, withdrawn.Body);
            }

            CvResult uploaded = await bed.Cvs.UploadAsync(token, candidate, file, fileName: "Ayşe Nur Yılmaz CV.pdf");

            uploaded.Status.ShouldBe(HttpStatusCode.OK, uploaded.Text);
            (uploaded.CacheControl, uploaded.Pragma).ShouldBe(("no-store", "no-cache"));
            var cv = uploaded.Json.GetProperty("cv");
            cv.GetProperty("format").GetString().ShouldBe(format.ToString());
            cv.GetProperty("sizeBytes").GetInt32().ShouldBe(file.Length);
            (cv.GetProperty("pageCount").ValueKind == System.Text.Json.JsonValueKind.Null ? (int?)null : cv.GetProperty("pageCount").GetInt32()).ShouldBe(pages);
            cv.GetProperty("textState").GetString().ShouldBe("TextRead");
            cv.GetProperty("uploadedByName").GetString().ShouldBe(token == bed.Sena ? "Sena Specialist" : "Mert Manager");

            CvResult original = await bed.Cvs.OriginalAsync(token, candidate, uploaded.CvId!.Value);
            original.Status.ShouldBe(HttpStatusCode.OK);
            original.Body.ShouldBe(file);
            original.ContentType.ShouldBe(format == CvFormat.Pdf ? "application/pdf" : "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            original.FileName.ShouldNotBeNull().ShouldMatch(format == CvFormat.Pdf ? @"^A-\d{4}-cv\.pdf$" : @"^A-\d{4}-cv\.docx$");
            (original.CacheControl, original.NoSniff).ShouldBe(("no-store", "nosniff"));

            CvResult evidence = await bed.Cvs.EvidenceTextAsync(token, candidate, uploaded.CvId!.Value);
            evidence.Status.ShouldBe(HttpStatusCode.OK);
            evidence.CacheControl.ShouldBe("no-store");
            evidence.Json.GetProperty("sections").GetArrayLength().ShouldBe(pages ?? 1);
        }

        (await bed.Cvs.StoredAsync()).Count.ShouldBe(3);
        (await bed.Cvs.RecordsAsync()).Select(r => r.Kind).ShouldBe(Enumerable.Repeat(CandidateCvRecordKind.Uploaded, 3));
    }

    [Fact]
    public async Task AC1_a_5_MB_file_is_accepted_and_5_MB_plus_one_byte_is_refused_as_too_large()
    {
        await using Bed bed = await InstallAsync();
        Guid first = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        Guid second = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Oliver Brennan-Hartley");

        (await bed.Cvs.UploadAsync(bed.Sena, first, SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], padToBytes: CandidateCv.MaxSizeBytes))).Status.ShouldBe(HttpStatusCode.OK);
        CvResult refused = await bed.Cvs.UploadAsync(bed.Sena, second, SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], padToBytes: CandidateCv.MaxSizeBytes + 1));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.too-large"));
        (await bed.Cvs.StoredAsync()).Select(c => c.CandidateId).ShouldBe([first]);
    }

    // ---- AC-2, AC-3 ----

    [Fact]
    public async Task AC2_refused_files_answer_their_own_reason_and_leave_no_cv_and_no_record()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        (string Code, byte[] File)[] refusals =
        [
            ("cvs.empty", []),
            ("cvs.unsupported-format", Encoding.UTF8.GetBytes("Plain text named cv.pdf, not a PDF at all, with enough words in it.")),
            ("cvs.unsupported-format", [(byte)'M', (byte)'Z', 0x90, 0x00, .. new byte[300]]),
            ("cvs.macros", SyntheticDocx.Build(new DocxContent { Paragraphs = ["Synthetic CV"], VbaProject = true })),
            ("cvs.too-many-pages", SyntheticPdf.Pages(21)),
            ("cvs.protected", SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], new PdfPasswords("user", "owner"))),
            ("cvs.damaged", SyntheticCvs.TurkishPdf()[..1000]),
            ("cvs.doctype", SyntheticDocx.Build(new DocxContent { Paragraphs = ["&ext;"], DocumentType = true })),
        ];

        foreach ((string code, byte[] file) in refusals)
        {
            CvResult refused = await bed.Cvs.UploadAsync(bed.Sena, candidate, file);
            (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, code), code);
        }

        CvResult notAForm = await bed.Cvs.SendAsync(HttpMethod.Post, CvApi.Url(candidate), new StringContent("{}", Encoding.UTF8, "application/json"), bed.Sena);
        (notAForm.Status, notAForm.Code).ShouldBe((HttpStatusCode.BadRequest, "cvs.empty"));
        (await bed.Cvs.StoredAsync()).ShouldBeEmpty();
        (await bed.Cvs.RecordsAsync()).ShouldBeEmpty();
        (await bed.Cvs.GetAsync(bed.Sena, candidate)).Json.GetProperty("cvId").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task AC2_a_second_upload_and_an_upload_after_the_retention_end_are_refused_and_the_last_day_is_accepted()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        Guid lastDay = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Oliver Brennan-Hartley", retentionEndsOn: Iso(bed.Cvs.Candidates.Today.AddDays(1)));
        Guid ended = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Işık Çağlar Öztürk", retentionEndsOn: Iso(bed.Cvs.Candidates.Today.AddDays(1)));
        await bed.Cvs.UploadedAsync(bed.Sena, candidate, SyntheticCvs.TurkishPdf());

        CvResult again = await bed.Cvs.UploadAsync(bed.Sena, candidate, SyntheticCvs.EnglishPdf());
        (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "cvs.already-exists"));

        bed.Install.Clock.Advance(TimeSpan.FromDays(1)); // lastDay's retention ends today: still accepted
        string sena = await bed.Install.TokenAsync("sena@acme.test");
        (await bed.Cvs.UploadAsync(sena, lastDay, SyntheticCvs.EnglishPdf())).Status.ShouldBe(HttpStatusCode.OK);
        bed.Install.Clock.Advance(TimeSpan.FromDays(1)); // ended's retention ended yesterday
        sena = await bed.Install.TokenAsync("sena@acme.test");
        CvResult afterEnd = await bed.Cvs.UploadAsync(sena, ended, SyntheticCvs.TurkishDocx());

        (afterEnd.Status, afterEnd.Code).ShouldBe((HttpStatusCode.Conflict, "cvs.retention-ended"));
        (await bed.Cvs.RecordsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AC3_a_scan_is_kept_with_no_text_found_downloads_and_has_no_masked_text()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        byte[] scan = SyntheticPdf.Build([PdfPage.Scan()]);

        CvResult uploaded = await bed.Cvs.UploadAsync(bed.Sena, candidate, scan);

        uploaded.Json.GetProperty("cv").GetProperty("textState").GetString().ShouldBe("NoTextFound");
        (await bed.Cvs.OriginalAsync(bed.Sena, candidate, uploaded.CvId!.Value)).Body.ShouldBe(scan);
        CvResult noText = await bed.Cvs.EvidenceTextAsync(bed.Sena, candidate, uploaded.CvId!.Value);
        (noText.Status, noText.Code).ShouldBe((HttpStatusCode.Conflict, "cvs.no-text"));
        (await bed.Cvs.StoredAsync()).Single().EvidenceSealed.ShouldBeNull();
    }

    // ---- AC-6 ----

    [Fact]
    public async Task AC6_replace_and_remove_delete_the_old_rows_a_stale_id_is_changed_meanwhile_and_after_the_retention_end_only_removal_works()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, retentionEndsOn: Iso(bed.Cvs.Candidates.Today.AddDays(2)));
        Guid first = await bed.Cvs.UploadedAsync(bed.Sena, candidate, SyntheticCvs.TurkishPdf());

        CvResult replaced = await bed.Cvs.ReplaceAsync(bed.Mert, candidate, first, SyntheticCvs.TurkishDocx());
        replaced.Status.ShouldBe(HttpStatusCode.OK, replaced.Text);
        Guid second = replaced.CvId!.Value;
        second.ShouldNotBe(first);
        (await bed.Cvs.StoredAsync()).Select(c => c.Id).ShouldBe([second], "the old original and masked text no longer exist");

        CvResult stale = await bed.Cvs.ReplaceAsync(bed.Sena, candidate, first, SyntheticCvs.EnglishPdf());
        (stale.Status, stale.Code).ShouldBe((HttpStatusCode.Conflict, "cvs.changed"));
        (await bed.Cvs.RemoveAsync(bed.Sena, candidate, first)).Code.ShouldBe("cvs.changed");
        (await bed.Cvs.OriginalAsync(bed.Sena, candidate, first)).Code.ShouldBe("cvs.changed");

        bed.Install.Clock.Advance(TimeSpan.FromDays(3));
        string sena = await bed.Install.TokenAsync("sena@acme.test");
        CvResult card = await bed.Cvs.GetAsync(sena, candidate);
        card.Json.GetProperty("retentionEnded").GetBoolean().ShouldBeTrue();
        card.Json.GetProperty("cv").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        (await bed.Cvs.ReplaceAsync(sena, candidate, second, SyntheticCvs.EnglishPdf())).Code.ShouldBe("cvs.retention-ended");
        (await bed.Cvs.OriginalAsync(sena, candidate, second)).Code.ShouldBe("cvs.retention-ended");
        (await bed.Cvs.EvidenceTextAsync(sena, candidate, second)).Code.ShouldBe("cvs.retention-ended");

        CvResult removed = await bed.Cvs.RemoveAsync(sena, candidate, second);
        removed.Status.ShouldBe(HttpStatusCode.OK, removed.Text);
        (await bed.Cvs.StoredAsync()).ShouldBeEmpty();
        (await bed.Cvs.RecordsAsync()).Select(r => (r.Kind, r.CvId)).ShouldBe(
            [(CandidateCvRecordKind.Uploaded, first), (CandidateCvRecordKind.Replaced, second), (CandidateCvRecordKind.Removed, second)]);
    }

    // ---- AC-7 ----

    [Fact]
    public async Task AC7_hiring_managers_administrators_and_employees_are_refused_every_cv_action_and_another_organization_is_not_found()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena);
        Guid cvId = await bed.Cvs.UploadedAsync(bed.Sena, candidate, SyntheticCvs.TurkishPdf());
        List<CvRecordSnapshot> before = await SnapshotAsync(bed);

        foreach (string email in new[] { "hilal@acme.test", "ada@acme.test", "emre@acme.test" })
        {
            string token = await bed.Install.TokenAsync(email);
            foreach (CvResult refused in await EveryActionAsync(bed.Cvs, token, candidate, cvId))
            {
                refused.Status.ShouldBe(HttpStatusCode.Forbidden, email);
                refused.Text.ShouldNotContain("cvs.");
            }

            foreach (CvResult refused in await EveryActionAsync(bed.Cvs, token, Guid.NewGuid(), Guid.NewGuid()))
            {
                refused.Status.ShouldBe(HttpStatusCode.Forbidden, "refused before any lookup");
            }
        }

        string gizem = await bed.Install.TokenAsync("gizem@globex.test");
        foreach (CvResult notFound in await EveryActionAsync(bed.Cvs, gizem, candidate, cvId))
        {
            notFound.Status.ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (CvResult anonymous in await EveryActionAsync(bed.Cvs, null, candidate, cvId))
        {
            anonymous.Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await SnapshotAsync(bed)).ShouldBe(before);
    }

    private sealed record CvRecordSnapshot(Guid Id, Guid CandidateId, string Kind);

    private static async Task<List<CvRecordSnapshot>> SnapshotAsync(Bed bed) =>
    [
        .. (await bed.Cvs.StoredAsync()).Select(c => new CvRecordSnapshot(c.Id, c.CandidateId, "cv")),
        .. (await bed.Cvs.RecordsAsync()).Select(r => new CvRecordSnapshot(r.Id, r.CandidateId, r.Kind.ToString())),
    ];

    private static async Task<CvResult[]> EveryActionAsync(CvApi cvs, string? token, Guid candidate, Guid cvId) =>
    [
        await cvs.GetAsync(token, candidate),
        await cvs.UploadAsync(token, candidate, SyntheticCvs.EnglishPdf()),
        await cvs.ReplaceAsync(token, candidate, cvId, SyntheticCvs.EnglishPdf()),
        await cvs.RemoveAsync(token, candidate, cvId),
        await cvs.OriginalAsync(token, candidate, cvId),
        await cvs.EvidenceTextAsync(token, candidate, cvId),
    ];

    [Fact]
    public async Task AC7_no_answer_to_a_hiring_manager_holds_the_cvs_phrase_or_the_persons_data_and_the_evidence_row_shows_the_state_and_date()
    {
        await using Bed bed = await InstallAsync();
        var pipeline = new PipelineApi(bed.Install);
        string hilal = await bed.Install.TokenAsync("hilal@acme.test");
        Guid position = await pipeline.OpenPositionAsync(bed.Sena, bed.Install.Hilal.Id);
        SyntheticPerson oliver = SyntheticCvs.Oliver;
        Guid withText = await pipeline.ApplicationAsync(bed.Sena, position, oliver.FullName, oliver.Email, oliver.Phone);
        Guid withScan = await pipeline.ApplicationAsync(bed.Sena, position, "Işık Çağlar Öztürk", "isik.ozturk@example.test");
        Guid withoutCv = await pipeline.ApplicationAsync(bed.Sena, position, "Ayşe Nur Yılmaz", "ayse.yilmaz@example.test");
        Guid oliverId = (await bed.Cvs.Candidates.StoredByNameAsync(oliver.FullName)).Id;
        Guid isikId = (await bed.Cvs.Candidates.StoredByNameAsync("Işık Çağlar Öztürk")).Id;
        await bed.Cvs.UploadedAsync(bed.Sena, oliverId, SyntheticCvs.EnglishDocxWithPhrase());
        await bed.Cvs.UploadedAsync(bed.Sena, isikId, SyntheticPdf.Build([PdfPage.Scan()]));
        await pipeline.MovedAsync(bed.Sena, withText, ApplicationStage.Interview);

        string[] secrets = [SyntheticCvs.DistinctivePhrase, "Zephyrine", oliver.FullName, "Brennan", oliver.Email, oliver.Phone, "7946 0000"];
        List<(string What, string Body)> answers =
        [
            ("pipeline", (await pipeline.PipelineAsync(hilal, position)).Body),
            .. await Task.WhenAll(new[] { withText, withScan, withoutCv }.Select(async id => ($"application {id}", (await pipeline.GetAsync(hilal, id)).Body))),
        ];
        foreach ((string what, string body) in answers)
        {
            foreach (string secret in secrets)
            {
                body.Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"{what} holds {secret}");
                System.Text.RegularExpressions.Regex.Unescape(body).Contains(secret, StringComparison.OrdinalIgnoreCase).ShouldBeFalse($"{what} holds {secret} (decoded)");
            }
        }

        foreach ((Guid id, string state, bool dated) in new[] { (withText, "TextRead", true), (withScan, "NoTextFound", true), (withoutCv, "None", false) })
        {
            foreach (string token in new[] { hilal, bed.Sena })
            {
                ApiResult application = await pipeline.GetAsync(token, id);
                application.Json.GetProperty("evidence").GetString().ShouldBe(state);
                (application.Json.GetProperty("evidenceUploadedAt").ValueKind != System.Text.Json.JsonValueKind.Null).ShouldBe(dated);
            }
        }
    }

    // ---- AC-8 ----

    [Fact]
    public async Task AC8_the_stored_original_and_text_are_encrypted_and_a_cv_moved_to_another_candidate_fails_as_an_error()
    {
        await using Bed bed = await InstallAsync();
        Guid oliver = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Oliver Brennan-Hartley");
        Guid ayse = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Ayşe Nur Yılmaz");
        byte[] file = SyntheticCvs.EnglishDocxWithPhrase();
        Guid oliverCv = await bed.Cvs.UploadedAsync(bed.Sena, oliver, file);
        Guid ayseCv = await bed.Cvs.UploadedAsync(bed.Sena, ayse, SyntheticCvs.TurkishPdf());
        byte[] phrase = Encoding.UTF8.GetBytes(SyntheticCvs.DistinctivePhrase);

        foreach (CandidateCv stored in await bed.Cvs.StoredAsync())
        {
            stored.OriginalSealed.ShouldNotBe(file);
            stored.OriginalSealed.AsSpan().IndexOf(phrase).ShouldBe(-1);
            stored.EvidenceSealed!.AsSpan().IndexOf(phrase).ShouldBe(-1);
        }

        // As the owner, as an attacker with table access would: Oliver's sealed file put on Ayşe's row.
        await TestIdentities.ExecuteAsync(
            TestIdentities.OwnerOf(bed.ConnectionString),
            $"UPDATE candidate_cvs SET original_sealed = (SELECT original_sealed FROM candidate_cvs WHERE id = '{oliverCv}'), evidence_sealed = (SELECT evidence_sealed FROM candidate_cvs WHERE id = '{oliverCv}') WHERE id = '{ayseCv}'");

        CvResult moved = await bed.Cvs.OriginalAsync(bed.Sena, ayse, ayseCv);
        (moved.Status, moved.Code).ShouldBe((HttpStatusCode.InternalServerError, "cvs.unreadable"));
        moved.Body.AsSpan().IndexOf(phrase).ShouldBe(-1);
        (await bed.Cvs.EvidenceTextAsync(bed.Sena, ayse, ayseCv)).Code.ShouldBe("cvs.unreadable");
        (await bed.Cvs.OriginalAsync(bed.Sena, oliver, oliverCv)).Body.ShouldBe(file);
        // Plan 0024, fix round 1 (VERIFY round 1, F-7): the line names the candidate by its internal id, never its business id.
        bed.Logs.Lines.ShouldContain(l => l.Contains($"The stored CV of candidate {ayse}", StringComparison.Ordinal) && l.Contains("does not open", StringComparison.Ordinal));
        bed.Logs.Lines.ShouldNotContain(l => l.Contains("A-0002", StringComparison.Ordinal));
    }

    // ---- AC-9 ----

    [Fact]
    public async Task AC9_records_hold_no_file_or_text_the_database_refuses_to_rewrite_them_and_no_log_line_holds_the_file_name_or_text()
    {
        await using Bed bed = await InstallAsync();
        Guid candidate = await bed.Cvs.Candidates.RecordedAsync(bed.Sena, fullName: "Oliver Brennan-Hartley", email: "oliver.bh@example.test");
        byte[] file = SyntheticCvs.EnglishDocxWithPhrase();
        CvResult uploaded = await bed.Cvs.UploadAsync(bed.Sena, candidate, file, fileName: "Oliver-Brennan-Hartley-CV.docx");
        await bed.Cvs.EvidenceTextAsync(bed.Sena, candidate, uploaded.CvId!.Value);
        await bed.Cvs.OriginalAsync(bed.Sena, candidate, uploaded.CvId!.Value);
        await bed.Cvs.UploadAsync(bed.Sena, candidate, file[..500], fileName: "Oliver-Brennan-Hartley-CV-2.docx");
        await bed.Cvs.RemoveAsync(bed.Sena, candidate, uploaded.CvId!.Value);

        CandidateCvRecord[] records = [.. await bed.Cvs.RecordsAsync()];
        records.Select(r => (r.Kind, r.Arrival, r.Format, r.TextState, r.ActorUserId)).ShouldBe(
        [
            (CandidateCvRecordKind.Uploaded, CvArrival.Upload, CvFormat.Docx, CvTextState.TextRead, bed.Install.Specialist.Id),
            (CandidateCvRecordKind.Removed, CvArrival.Upload, CvFormat.Docx, CvTextState.TextRead, bed.Install.Specialist.Id),
        ]);

        string owner = TestIdentities.OwnerOf(bed.ConnectionString);
        foreach (string rewrite in new[] { "UPDATE candidate_cv_records SET kind = kind", "DELETE FROM candidate_cv_records", "TRUNCATE candidate_cv_records" })
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => TestIdentities.ExecuteAsync(owner, rewrite));
            refused.MessageText.ShouldBe("candidate_cv_records is append-only");
        }

        string[] lines = [.. bed.Logs.Lines];
        lines.ShouldContain(l => l.Contains($"CV Uploaded for candidate {candidate}", StringComparison.Ordinal));
        // The product's own lines (the framework's file result line names the download, A-0001-cv.docx: B-198).
        lines.Where(l => l.StartsWith("AnewHr.", StringComparison.Ordinal)).ShouldNotContain(l => l.Contains("A-0001", StringComparison.Ordinal), "the internal id, never the business id (plan 0024, fix round 1)");
        foreach (string secret in new[] { "Brennan", "Oliver-Brennan-Hartley-CV", SyntheticCvs.DistinctivePhrase, "Zephyrine", "oliver.bh@example.test" })
        {
            lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty($"no log line holds {secret}");
        }
    }
}
