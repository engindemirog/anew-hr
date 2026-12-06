using System.Net;
using System.Text;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0022 through the API on PostgreSQL: AC-1 (rows become candidates with applications in Screening, masked, numbered
/// consecutively, shown "by CSV import", no CV), AC-3 (a row on file refuses the import; a second import of the same file
/// creates nothing; another organization's candidate is no match), AC-4 (confirmation, position status, capacity, file
/// refusals with their row), AC-5 (all or nothing; the refusal list and the logs carry no value of the file nor its
/// name), AC-7 (one entry with its count, records naming it).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateImportEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static IEnumerable<(int Row, string? Column, string Code)> Refused(ApiResult answer) =>
        answer.Json.GetProperty("refused").EnumerateArray().Select(r => (
            r.GetProperty("row").GetInt32(),
            r.GetProperty("column").ValueKind == JsonValueKind.Null ? null : r.GetProperty("column").GetString(),
            r.GetProperty("code").GetString()!));

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task AC1_AC7_HR_imports_rows_as_masked_screening_applications_numbered_after_the_existing_ones(string email)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var pipeline = new PipelineApi(install);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string token = await install.TokenAsync(email);
        Guid position = await pipeline.OpenPositionAsync(sena);
        Guid byHand = await import.Candidates.RecordedAsync(sena, fullName: "Elle Kayıt", email: "elle@example.test");
        byte[] file = ImportApi.FileOf(
            import.Row("Zeynep Örnek", "zeynep@example.test", "+90 555 000 01 01", "Referral"),
            import.Row("Can \"Cano\" Deneme", null, "0555 000 01 02", "JobBoard").Replace("Can \"Cano\" Deneme", "\"Can \"\"Cano\"\" Deneme\"", StringComparison.Ordinal),
            import.Row("Ece Test", "ece@example.test"));

        ApiResult answer = await import.ImportAsync(token, position, file);

        (answer.Status, answer.Json.GetProperty("created").GetInt32()).ShouldBe((HttpStatusCode.Created, 3), answer.Body);
        answer.CacheControl.ShouldBe("no-store");
        Candidate[] created = [.. (await Task.WhenAll(new[] { "Zeynep Örnek", "Can \"Cano\" Deneme", "Ece Test" }.Select(import.Candidates.StoredByNameAsync)))];
        created.Select(c => c.BusinessId).ShouldBe(["A-0002", "A-0003", "A-0004"]);
        (created[0].Email, created[0].Phone, created[0].Source).ShouldBe(("zeynep@example.test", "+90 555 000 01 01", CandidateSource.Referral));
        (created[1].Email, created[1].Phone, created[1].Source).ShouldBe(((string?)null, "0555 000 01 02", CandidateSource.JobBoard));
        created.ShouldAllBe(c => c.ConsentStatus == ConsentStatus.Given && c.ConsentDate == import.Candidates.Today.AddDays(-1) && c.RetentionEndsOn == import.Candidates.Today.AddYears(1));

        List<JobApplication> applications = [.. (await import.Candidates.ApplicationsAsync()).Where(a => a.PositionId == position)];
        applications.Count.ShouldBe(3);
        applications.ShouldAllBe(a => a.Stage == ApplicationStage.Screening && a.Masked);
        ApiResult board = await pipeline.PipelineAsync(token, position);
        board.Json.GetProperty("applications").EnumerateArray().ShouldAllBe(a => a.GetProperty("masked").GetBoolean());
        board.Body.ShouldNotContain("Zeynep");

        (AuditLogEntry entry, AuditImportDetail detail) = (await import.EntriesAsync()).ShouldHaveSingleItem();
        (entry.Action, entry.PositionId, detail.CandidatesCreated).ShouldBe((AuditAction.CandidatesImported, (Guid?)position, (short)3));
        (await import.Candidates.CandidateRecordsAsync()).Where(r => r.ImportEntryId == entry.Id).Select(r => r.CandidateId).ShouldBe(created.Select(c => c.Id), ignoreOrder: true);
        (await import.Candidates.ApplicationRecordsAsync()).Count(r => r.ImportEntryId == entry.Id).ShouldBe(3);

        ApiResult details = await import.Candidates.GetAsync(token, created[0].Id);
        details.Json.GetProperty("addedByImport").GetBoolean().ShouldBeTrue();
        (await import.Candidates.GetAsync(token, byHand)).Json.GetProperty("addedByImport").GetBoolean().ShouldBeFalse();
        (await new CvApi(install).StoredAsync()).ShouldBeEmpty("an import attaches no CV");
    }

    [Fact]
    public async Task AC1_a_500_row_file_is_imported_whole_numbered_in_row_order()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        ApiResult answer = await import.ImportAsync(sena, position, import.File(500));

        (answer.Status, answer.Json.GetProperty("created").GetInt32()).ShouldBe((HttpStatusCode.Created, 500), answer.Body);
        (await import.Candidates.StoredByNameAsync("aday 1")).BusinessId.ShouldBe("A-0001");
        (await import.Candidates.StoredByNameAsync("aday 500")).BusinessId.ShouldBe("A-0500");
        (await import.EntriesAsync()).ShouldHaveSingleItem().Detail.CandidatesCreated.ShouldBe((short)500);
    }

    [Fact]
    public async Task AC5_a_refused_row_refuses_the_whole_import_lists_rows_and_columns_only_and_takes_no_number()
    {
        var logs = new CapturingLoggerProvider();
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), logs);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        byte[] file = ImportApi.FileOf(
            import.Row("Distinctive Seeded", "distinctive.seeded@example.test"),
            import.Row("=SUM(A1)", "formula@example.test"),
            import.Row("Third Person", "not-an-email", source: "Fax"));

        ApiResult answer = await import.ImportAsync(sena, position, file, fileName: "secret-applicants-list.csv");

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), answer.Body);
        Refused(answer).ShouldBe([(3, "full_name", "Formula"), (4, "email", "Email"), (4, "source", "Source")]);
        answer.Json.GetProperty("more").GetInt32().ShouldBe(0);
        foreach (string seeded in new[] { "Distinctive", "distinctive.seeded", "SUM(", "not-an-email", "Fax", "secret-applicants" })
        {
            answer.Body.ShouldNotContain(seeded);
            logs.Lines.ShouldNotContain(l => l.Contains(seeded, StringComparison.Ordinal), seeded);
        }

        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
        (await import.AllEntriesAsync()).ShouldBe(0);
        (await import.Candidates.RecordAsync(sena, email: "next@example.test")).Json.GetProperty("businessId").GetString().ShouldBe("A-0001");
    }

    [Fact]
    public async Task AC5_a_successful_import_logs_no_value_of_the_file_nor_its_name()
    {
        var logs = new CapturingLoggerProvider();
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation(), logs);
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        ApiResult answer = await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("Distinctive Seeded", "distinctive.seeded@example.test", "+90 555 000 07 77")), fileName: "secret-applicants-list.csv");

        answer.Status.ShouldBe(HttpStatusCode.Created, answer.Body);
        logs.Lines.ShouldContain(l => l.Contains("created 1 candidates", StringComparison.Ordinal));
        foreach (string seeded in new[] { "Distinctive", "distinctive.seeded", "555 000 07 77", "secret-applicants" })
        {
            logs.Lines.ShouldNotContain(l => l.Contains(seeded, StringComparison.Ordinal), seeded);
        }
    }

    [Fact]
    public async Task AC3_a_row_on_file_refuses_the_import_a_second_import_creates_nothing_and_another_organization_is_no_match()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        Guid foreign = await install.Positions.InStatusAsync(gizem, PositionStatus.Open, install.GlobexHiringManager.Id);
        await import.Candidates.RecordedAsync(sena, fullName: "On File", email: "Onfile@Example.test", phone: "+90 555 000 02 02");

        ApiResult refused = await import.ImportAsync(sena, position, ImportApi.FileOf(
            import.Row("New Person", "new@example.test"),
            import.Row("Same Mail", "onfile@example.TEST"),
            import.Row("Same Phone", null, "0090-555-000-02-02".Replace("0090-", "+90 ", StringComparison.Ordinal))));
        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), refused.Body);
        Refused(refused).ShouldBe([(3, "email", "OnFile"), (4, "phone", "OnFile")]);
        refused.Body.ShouldNotContain("A-0001", Case.Sensitive, "a match names no candidate");

        byte[] file = import.File(2);
        (await import.ImportAsync(sena, position, file)).Status.ShouldBe(HttpStatusCode.Created);
        ApiResult again = await import.ImportAsync(sena, position, file);
        Refused(again).Select(r => (r.Row, r.Code)).ShouldBe([(2, "OnFile"), (3, "OnFile")]);
        (await import.Candidates.CandidateCountAsync()).ShouldBe(3);

        ApiResult other = await import.ImportAsync(gizem, foreign, file);
        (other.Status, other.Json.GetProperty("created").GetInt32()).ShouldBe((HttpStatusCode.Created, 2), "another organization's candidates are no match");
    }

    /// <summary>VERIFY round 1, F-1 (review M-1): the database and the file compute the e-mail key by one rule (ASCII letters fold).</summary>
    private const string DottedCapital = "İLKYAZ.QA22@import.example.test";

    [Fact]
    public async Task AC3_a_stored_address_with_a_dotted_capital_i_is_on_file_for_an_import_of_the_same_bytes()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        await import.Candidates.RecordedAsync(sena, fullName: "On File", email: DottedCapital);

        ApiResult answer = await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("Same Bytes", DottedCapital)));

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), answer.Body);
        Refused(answer).ShouldBe([(2, "email", "OnFile")]);
        (await import.Candidates.CandidateCountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AC3_the_same_dotted_capital_i_address_twice_in_one_file_refuses_both_rows()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        ApiResult answer = await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("First", DottedCapital), import.Row("Second", DottedCapital)));

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), answer.Body);
        Refused(answer).ShouldBe([(2, "email", "DuplicateInFile"), (3, "email", "DuplicateInFile")]);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC3_re_importing_a_one_row_file_with_a_dotted_capital_i_is_refused_and_creates_nothing()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        byte[] file = ImportApi.FileOf(import.Row("Once Only", DottedCapital));

        (await import.ImportAsync(sena, position, file)).Status.ShouldBe(HttpStatusCode.Created);
        ApiResult again = await import.ImportAsync(sena, position, file);

        (again.Status, again.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), again.Body);
        Refused(again).ShouldBe([(2, "email", "OnFile")]);
        (await import.CountsAsync()).ShouldBe((1, 1, 1, 1));
    }

    [Fact]
    public async Task AC3_on_file_the_ASCII_letters_fold_and_dotted_or_dotless_i_and_other_letters_match_only_themselves()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        (string Stored, string Imported, bool OnFile)[] cases =
        [
            ("ILKER.A@import.example.test", "ilker.a@IMPORT.example.test", true),
            ("İLKER.B@import.example.test", "İlker.b@import.example.test", true),
            ("İLKER.C@import.example.test", "ilker.c@import.example.test", false),
            ("ılker.d@import.example.test", "ilker.d@import.example.test", false),
            ("ılker.e@import.example.test", "ILKER.E@import.example.test", false),
            ("ılker.f@import.example.test", "ıLKER.F@import.example.test", true),
            ("ÇAĞRI.G@import.example.test", "çağrı.g@import.example.test", false),
            ("ÇAĞRI.H@import.example.test", "ÇaĞri.h@import.example.test", true),
        ];
        foreach ((string stored, _, _) in cases)
        {
            await import.Candidates.RecordedAsync(sena, fullName: "On File", email: stored);
        }

        ApiResult answer = await import.ImportAsync(sena, position, ImportApi.FileOf([.. cases.Select((c, i) => import.Row($"Row {i}", c.Imported))]));

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), answer.Body);
        Refused(answer).ShouldBe([.. cases.Select((c, i) => (Row: i + 2, c.OnFile)).Where(c => c.OnFile).Select(c => (c.Row, (string?)"email", "OnFile"))]);
    }

    [Fact]
    public async Task AC3_the_email_index_folds_by_the_C_collation_as_the_match_does()
    {
        string connectionString = postgres.NewInstallation();
        await using PositionInstall install = await PositionInstall.CreateAsync(connectionString);

        string definition = (await TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(connectionString),
            "SELECT indexdef FROM pg_indexes WHERE indexname = 'ix_candidates_tenant_lower_email'")).Single();

        definition.ShouldContain("lower(");
        definition.ShouldContain("COLLATE \"C\"");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task AC4_an_import_without_the_confirmation_is_refused_and_writes_nothing(bool? confirmed)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        ApiResult answer = await import.ImportAsync(sena, position, import.File(1), confirmed);

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.BadRequest, "import.not-confirmed"), answer.Body);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Theory]
    [InlineData(PositionStatus.Draft)]
    [InlineData(PositionStatus.Closed)]
    public async Task AC4_a_draft_or_closed_position_is_refused_as_not_open(PositionStatus status)
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await install.Positions.InStatusAsync(sena, status, install.Hilal.Id);

        ApiResult answer = await import.ImportAsync(sena, position, import.File(1));

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.Conflict, "applications.position-not-open"), answer.Body);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC8_another_organizations_position_and_an_unknown_one_are_not_found_alike()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        Guid foreign = await install.Positions.InStatusAsync(gizem, PositionStatus.Open, install.GlobexHiringManager.Id);

        ApiResult other = await import.ImportAsync(sena, foreign, import.File(1));
        ApiResult unknown = await import.ImportAsync(sena, Guid.NewGuid(), import.File(1));

        (other.Status, other.Code).ShouldBe((HttpStatusCode.NotFound, unknown.Code));
        unknown.Status.ShouldBe(HttpStatusCode.NotFound);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC4_a_malformed_form_is_refused_as_unreadable_without_a_row()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        var broken = new ByteArrayContent(Encoding.ASCII.GetBytes("--b\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.csv\"\r\n\r\n" + ImportApi.Heading));
        broken.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=b");

        ApiResult answer = await import.SendAsync(sena, position, broken);

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.BadRequest, "import.form-unreadable"), answer.Body);
        answer.Json.TryGetProperty("row", out _).ShouldBeFalse();
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC2_AC4_a_nul_character_in_a_field_is_refused_at_its_row_and_column_and_a_utf16_file_as_not_utf8()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);

        ApiResult nul = await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("Valid Row", "valid@example.test"), import.Row("Nul\u0000Name", "nul@example.test")));
        ApiResult utf16 = await import.ImportAsync(sena, position, Encoding.Unicode.GetBytes(ImportApi.Heading + "\r\n" + import.Row("Wide Row", "wide@example.test")));

        (nul.Status, nul.Code).ShouldBe((HttpStatusCode.Conflict, "import.rows-refused"), nul.Body);
        Refused(nul).ShouldBe([(3, "full_name", "Character")]);
        (utf16.Status, utf16.Code).ShouldBe((HttpStatusCode.BadRequest, "import.not-utf8"), utf16.Body);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC4_file_refusals_answer_their_reason_and_row()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        byte[] latin = [.. Encoding.UTF8.GetBytes(ImportApi.Heading + "\n"), .. Encoding.Latin1.GetBytes(import.Row("Çağrı Ünal", "c@example.test"))];

        ApiResult notUtf8 = await import.ImportAsync(sena, position, latin);
        ApiResult damaged = await import.ImportAsync(sena, position, ImportApi.FileOf(import.Row("One", "one@example.test"), "\"Two,two@example.test"));
        ApiResult headings = await import.ImportAsync(sena, position, Encoding.UTF8.GetBytes("name,email\nA,a@example.test"));
        ApiResult empty = await import.ImportAsync(sena, position, []);
        ApiResult noPart = await import.SendAsync(sena, position, new MultipartFormDataContent { { new StringContent("true"), "confirmed" } });

        (notUtf8.Status, notUtf8.Code).ShouldBe((HttpStatusCode.BadRequest, "import.not-utf8"));
        (damaged.Status, damaged.Code, damaged.Json.GetProperty("row").GetInt32()).ShouldBe((HttpStatusCode.BadRequest, "import.damaged", 3));
        headings.Code.ShouldBe("import.headings");
        empty.Code.ShouldBe("import.empty");
        noPart.Code.ShouldBe("import.empty");
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC4_a_body_over_the_limit_is_refused_as_too_large_without_being_kept()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        byte[] large = new byte[(1024 * 1024) + (80 * 1024)];
        Array.Fill(large, (byte)'a');

        ApiResult answer = await import.ImportAsync(sena, position, large);

        (answer.Status, answer.Code).ShouldBe((HttpStatusCode.BadRequest, "import.too-large"), answer.Body);
        (await import.CountsAsync()).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public async Task AC4_a_position_reaching_500_applications_accepts_up_to_it_and_refuses_beyond_with_the_places_left()
    {
        await using PositionInstall install = await PositionInstall.CreateAsync(postgres.NewInstallation());
        var import = new ImportApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        Guid position = await new PipelineApi(install).OpenPositionAsync(sena);
        (await import.ImportAsync(sena, position, import.File(499))).Status.ShouldBe(HttpStatusCode.Created);

        ApiResult refused = await import.ImportAsync(sena, position, import.File(2, "more"));
        ApiResult accepted = await import.ImportAsync(sena, position, import.File(1, "last"));

        (refused.Status, refused.Code, refused.Json.GetProperty("placesLeft").GetInt32()).ShouldBe((HttpStatusCode.Conflict, "import.too-many-applications", 1), refused.Body);
        accepted.Status.ShouldBe(HttpStatusCode.Created, accepted.Body);
        (await import.Candidates.ApplicationsAsync()).Count(a => a.PositionId == position).ShouldBe(500);
    }
}
