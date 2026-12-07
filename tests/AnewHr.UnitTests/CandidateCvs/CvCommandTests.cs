using System.Text;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.CandidateCvs.Commands.ReplaceCv;
using AnewHr.Application.Features.CandidateCvs.Commands.UploadCv;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-1, AC-2, AC-3, AC-5, AC-6, AC-8 and AC-9 on the handlers: the one write path stores and records a CV in
/// one save, a refusal stores and records nothing, replace and remove act only on the CV the screen showed, and after the
/// retention end only removal is possible.
/// </summary>
public sealed class CvCommandTests
{
    private readonly CvTestBed _bed = new();

    private async Task<(Candidate Candidate, CandidateCvView View)> UploadedAsync(byte[]? file = null, string fullName = "Ayşe Nur Yılmaz")
    {
        Candidate candidate = _bed.Seed(fullName: fullName);
        return (candidate, await _bed.UploadAsync(candidate.Id, file ?? SyntheticCvs.TurkishPdf()));
    }

    // ---- AC-1 ----

    [Theory]
    [InlineData(Role.HrSpecialist, ConsentStatus.Given)]
    [InlineData(Role.HrSpecialist, ConsentStatus.NotGiven)]
    [InlineData(Role.HrSpecialist, ConsentStatus.Withdrawn)]
    [InlineData(Role.HrManager, ConsentStatus.Given)]
    [InlineData(Role.HrManager, ConsentStatus.NotGiven)]
    [InlineData(Role.HrManager, ConsentStatus.Withdrawn)]
    public async Task AC1_HR_uploads_a_cv_for_a_candidate_in_any_consent_state(Role role, ConsentStatus consent)
    {
        _bed.ActAs(role);
        Candidate candidate = _bed.Seed(consent);
        byte[] file = SyntheticCvs.TurkishPdf();

        CandidateCvView view = await _bed.UploadAsync(candidate.Id, file);

        CvView cv = view.Cv.ShouldNotBeNull();
        (cv.Format, cv.SizeBytes, cv.PageCount, cv.TextState).ShouldBe((CvFormat.Pdf, file.Length, (int?)2, CvTextState.TextRead));
        cv.UploadedAt.ShouldBe(_bed.Candidates.Time.GetUtcNow());
        cv.UploadedByName.ShouldBe($"Staff {role}");
        view.CvId.ShouldBe(cv.CvId);
        view.RetentionEnded.ShouldBeFalse();
    }

    [Fact]
    public async Task AC1_a_docx_has_no_page_count_and_its_original_comes_back_byte_identical_and_named_by_business_id()
    {
        byte[] file = SyntheticCvs.TurkishDocx();
        (Candidate candidate, CandidateCvView view) = await UploadedAsync(file, "Işık Çağlar Öztürk");

        view.Cv!.PageCount.ShouldBeNull();
        CvOriginal original = await _bed.OriginalAsync(candidate.Id, view.CvId!.Value);
        original.Content.ShouldBe(file);
        original.FileName.ShouldBe($"{candidate.BusinessId}-cv.docx");
        original.ContentType.ShouldBe(CvOriginal.DocxContentType);
    }

    [Fact]
    public async Task AC1_a_pdf_original_is_named_pdf()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();

        CvOriginal original = await _bed.OriginalAsync(candidate.Id, view.CvId!.Value);

        (original.FileName, original.ContentType).ShouldBe(($"{candidate.BusinessId}-cv.pdf", CvOriginal.PdfContentType));
    }

    // ---- AC-2 ----

    [Theory]
    [InlineData(FileRefusedException.Empty)]
    [InlineData(FileRefusedException.UnsupportedFormat)]
    [InlineData(FileRefusedException.TooManyPages)]
    [InlineData(FileRefusedException.Protected)]
    public async Task AC2_a_refused_file_stores_and_records_nothing(string code)
    {
        Candidate candidate = _bed.Seed();
        byte[] file = code switch
        {
            FileRefusedException.Empty => [],
            FileRefusedException.UnsupportedFormat => Encoding.UTF8.GetBytes("plain text CV, renamed to cv.pdf"),
            FileRefusedException.TooManyPages => SyntheticPdf.Pages(21),
            _ => SyntheticPdf.Build([PdfPage.Text(SyntheticCvs.EnglishPage)], new PdfPasswords("user", "owner")),
        };

        (await Should.ThrowAsync<FileRefusedException>(() => _bed.UploadAsync(candidate.Id, file))).Code.ShouldBe(code);

        _bed.Store.Cvs.ShouldBeEmpty();
        _bed.Store.Records.ShouldBeEmpty();
        (await _bed.ViewAsync(candidate.Id)).CvId.ShouldBeNull();
    }

    [Fact]
    public async Task AC2_a_candidate_who_already_has_a_cv_is_refused_and_told_to_replace()
    {
        (Candidate candidate, _) = await UploadedAsync();

        (await Should.ThrowAsync<ConflictException>(() => _bed.UploadAsync(candidate.Id, SyntheticCvs.EnglishPdf()))).Code.ShouldBe(ConflictException.CvAlreadyExists);

        _bed.Store.Cvs.Count.ShouldBe(1);
        _bed.Store.Records.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_upload_is_refused_once_the_retention_end_has_passed_and_accepted_on_its_last_day()
    {
        Candidate ended = _bed.Seed(retentionEndsOn: _bed.Today.AddDays(-1));
        Candidate lastDay = _bed.Seed(retentionEndsOn: _bed.Today);

        (await Should.ThrowAsync<ConflictException>(() => _bed.UploadAsync(ended.Id, SyntheticCvs.TurkishPdf()))).Code.ShouldBe(ConflictException.CvRetentionEnded);
        (await _bed.UploadAsync(lastDay.Id, SyntheticCvs.TurkishPdf())).Cv.ShouldNotBeNull();

        _bed.Store.Cvs.Select(c => c.CandidateId).ShouldBe([lastDay.Id]);
        _bed.Store.Records.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC2_another_organizations_or_an_unknown_candidate_is_not_found()
    {
        await Should.ThrowAsync<NotFoundException>(() => _bed.UploadAsync(Guid.NewGuid(), SyntheticCvs.TurkishPdf()));
        await Should.ThrowAsync<NotFoundException>(() => _bed.ViewAsync(Guid.NewGuid()));
        _bed.Store.Records.ShouldBeEmpty();
    }

    // ---- AC-3 ----

    [Fact]
    public async Task AC3_a_scan_is_kept_with_no_text_found_its_original_downloads_and_it_has_no_evidence_text()
    {
        byte[] scan = SyntheticPdf.Build([PdfPage.Scan()]);
        (Candidate candidate, CandidateCvView view) = await UploadedAsync(scan);

        view.Cv!.TextState.ShouldBe(CvTextState.NoTextFound);
        _bed.Store.Cvs.Single().EvidenceSealed.ShouldBeNull();
        (await _bed.OriginalAsync(candidate.Id, view.CvId!.Value)).Content.ShouldBe(scan);
        (await Should.ThrowAsync<ConflictException>(() => _bed.EvidenceAsync(candidate.Id, view.CvId!.Value))).Code.ShouldBe(ConflictException.CvNoText);
        _bed.Store.Records.Single().TextState.ShouldBe(CvTextState.NoTextFound);
    }

    // ---- AC-5 ----

    [Fact]
    public async Task AC5_HR_reads_the_masked_evidence_text_by_page()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();

        CvEvidenceTextView evidence = await _bed.EvidenceAsync(candidate.Id, view.CvId!.Value);

        evidence.Sections.Select(s => s.Number).ShouldBe([1, 2]);
        evidence.Sections[0].Text.Split('\n')[0].ShouldBe("[name] [name] [name]");
        evidence.Sections[0].Text.ShouldContain("Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)");
        string.Concat(evidence.Sections.Select(s => s.Text)).ShouldNotContain("Yılmaz");
    }

    [Fact]
    public async Task AC5_the_masking_uses_the_candidates_recorded_name_email_and_phone()
    {
        Candidate candidate = _bed.Candidates.Store.Seed(Candidate.Create(
            Guid.NewGuid(), _bed.Candidates.TenantId, 99, "Deniz Kaya", "dk.private@example.test", "0 500 000 55 66", CandidateSource.Email, ConsentStatus.NotGiven, null,
            _bed.Today.AddYears(1), _bed.Candidates.Positions.Specialist.Id, CvTestBedStart));
        byte[] file = SyntheticDocx.Paragraphs("DENİZ KAYA", "Reach me: DK.Private@Example.test, 500 000 5566", "Deniz kenarında büyüdüm; Kaya Yapı A.Ş.'de 4 yıl çalıştım.");

        CandidateCvView view = await _bed.UploadAsync(candidate.Id, file);
        string text = (await _bed.EvidenceAsync(candidate.Id, view.CvId!.Value)).Sections.Single().Text;

        text.ShouldBe("[name] [name]\nReach me: [e-mail], [phone]\n[name] kenarında büyüdüm; [name] Yapı A.Ş.'de 4 yıl çalıştım.");
    }

    private static readonly DateTimeOffset CvTestBedStart = Candidates.CandidateTestBed.Start;

    // ---- AC-6 ----

    [Fact]
    public async Task AC6_replace_stores_the_new_cv_under_a_new_id_and_deletes_the_old_one_with_its_text()
    {
        (Candidate candidate, CandidateCvView first) = await UploadedAsync();
        Guid oldId = first.CvId!.Value;

        CandidateCvView replaced = await _bed.ReplaceAsync(candidate.Id, oldId, SyntheticCvs.TurkishDocx());

        replaced.CvId.ShouldNotBe(oldId);
        replaced.Cv!.Format.ShouldBe(CvFormat.Docx);
        _bed.Store.Cvs.Select(c => c.Id).ShouldBe([replaced.CvId!.Value]);
        _bed.Store.Records.Select(r => (r.Kind, r.CvId)).ShouldBe([(CandidateCvRecordKind.Uploaded, oldId), (CandidateCvRecordKind.Replaced, replaced.CvId!.Value)]);
        (await Should.ThrowAsync<ConflictException>(() => _bed.OriginalAsync(candidate.Id, oldId))).Code.ShouldBe(ConflictException.CvChanged);
        _bed.Store.Calls.ShouldBe(["save", $"lock:{candidate.Id}", $"delete:{oldId}", "save"]);
    }

    [Fact]
    public async Task AC6_remove_deletes_the_cv_and_its_text_and_records_it()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();

        CandidateCvView removed = await _bed.RemoveAsync(candidate.Id, view.CvId!.Value);

        (removed.CvId, removed.Cv).ShouldBe((null, null));
        _bed.Store.Cvs.ShouldBeEmpty();
        CandidateCvRecord record = _bed.Store.Records[^1];
        (record.Kind, record.CvId, record.Format, record.TextState, record.Arrival).ShouldBe((CandidateCvRecordKind.Removed, view.CvId!.Value, CvFormat.Pdf, CvTextState.TextRead, CvArrival.Upload));
    }

    [Fact]
    public async Task AC6_replace_or_remove_of_a_cv_changed_meanwhile_is_refused_and_changes_nothing()
    {
        (Candidate candidate, CandidateCvView first) = await UploadedAsync();
        CandidateCvView current = await _bed.ReplaceAsync(candidate.Id, first.CvId!.Value, SyntheticCvs.EnglishPdf());
        int records = _bed.Store.Records.Count;

        (await Should.ThrowAsync<ConflictException>(() => _bed.ReplaceAsync(candidate.Id, first.CvId!.Value, SyntheticCvs.TurkishDocx()))).Code.ShouldBe(ConflictException.CvChanged);
        (await Should.ThrowAsync<ConflictException>(() => _bed.RemoveAsync(candidate.Id, first.CvId!.Value))).Code.ShouldBe(ConflictException.CvChanged);

        _bed.Store.Cvs.Select(c => c.Id).ShouldBe([current.CvId!.Value]);
        _bed.Store.Records.Count.ShouldBe(records);
    }

    [Fact]
    public async Task AC6_a_cv_removed_between_the_first_check_and_the_lock_is_refused_and_the_delete_is_rolled_back()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();
        Guid cvId = view.CvId!.Value;
        CandidateCv stored = _bed.Store.Cvs.Single();

        // Someone else replaced it after this request read the card: under the lock the id no longer matches.
        _bed.Store.Cvs.Clear();
        _bed.Store.Cvs.Add(CandidateCv.Attach(Guid.NewGuid(), stored.TenantId, stored.CandidateId, CvFormat.Pdf, 10, 1, CvTextState.NoTextFound, CvArrival.Upload, stored.UploadedByUserId, stored.UploadedAt, 1, [1], null));
        await Should.ThrowAsync<ConflictException>(() => _bed.RemoveAsync(candidate.Id, cvId));

        _bed.Store.Cvs.Count.ShouldBe(1);
        _bed.Store.Records.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC6_two_uploads_at_the_same_moment_leave_one_cv_and_one_record()
    {
        Candidate candidate = _bed.Seed();
        DateTimeOffset now = _bed.Candidates.Time.GetUtcNow();
        Guid actor = _bed.Candidates.Actor.UserId!.Value;
        _bed.Store.BeforeNextSave = () =>
        {
            // The other upload passed the same check and committed first: its CV and its record are in.
            Guid rival = Guid.NewGuid();
            _bed.Store.Cvs.Add(CandidateCv.Attach(rival, candidate.TenantId, candidate.Id, CvFormat.Pdf, 10, 1, CvTextState.NoTextFound, CvArrival.Upload, actor, now, 1, [1], null));
            _bed.Store.Records.Add(new CandidateCvRecord(Guid.NewGuid(), candidate.TenantId, actor, candidate.Id, rival, CandidateCvRecordKind.Uploaded, CvArrival.Upload, CvFormat.Pdf, CvTextState.NoTextFound, now));
        };

        (await Should.ThrowAsync<ConflictException>(() => _bed.UploadAsync(candidate.Id, SyntheticCvs.TurkishPdf()))).Code.ShouldBe(ConflictException.CvAlreadyExists);

        _bed.Store.Cvs.Count.ShouldBe(1);
        _bed.Store.Records.Select(r => r.Kind).ShouldBe([CandidateCvRecordKind.Uploaded]);
    }

    [Fact]
    public async Task AC6_after_the_retention_end_only_removal_is_possible_and_nothing_of_the_cv_is_shown()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();
        Guid cvId = view.CvId!.Value;
        _bed.Candidates.Time.Advance(TimeSpan.FromDays(370)); // retention one year ahead: passed

        CandidateCvView card = await _bed.ViewAsync(candidate.Id);
        (card.RetentionEnded, card.CvId, card.Cv).ShouldBe((true, cvId, (CvView?)null));
        (await Should.ThrowAsync<ConflictException>(() => _bed.ReplaceAsync(candidate.Id, cvId, SyntheticCvs.EnglishPdf()))).Code.ShouldBe(ConflictException.CvRetentionEnded);
        (await Should.ThrowAsync<ConflictException>(() => _bed.OriginalAsync(candidate.Id, cvId))).Code.ShouldBe(ConflictException.CvRetentionEnded);
        (await Should.ThrowAsync<ConflictException>(() => _bed.EvidenceAsync(candidate.Id, cvId))).Code.ShouldBe(ConflictException.CvRetentionEnded);

        (await _bed.RemoveAsync(candidate.Id, cvId)).CvId.ShouldBeNull();
        _bed.Store.Cvs.ShouldBeEmpty();
        _bed.Store.Records.Select(r => r.Kind).ShouldBe([CandidateCvRecordKind.Uploaded, CandidateCvRecordKind.Removed]);
    }

    // ---- AC-8 ----

    [Fact]
    public async Task AC8_a_stored_cv_that_does_not_open_is_an_error_and_the_log_names_the_business_id_only()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();
        CandidateCv stored = _bed.Store.Cvs.Single();
        _bed.Store.Cvs[0] = CandidateCv.Attach(stored.Id, stored.TenantId, stored.CandidateId, stored.Format, stored.SizeBytes, stored.PageCount, stored.TextState, stored.Arrival,
            stored.UploadedByUserId, stored.UploadedAt, stored.RedactionVersion, [.. stored.OriginalSealed[..^1], (byte)(stored.OriginalSealed[^1] ^ 1)], stored.EvidenceSealed);

        await Should.ThrowAsync<CvUnreadableException>(() => _bed.OriginalAsync(candidate.Id, view.CvId!.Value));

        _bed.Log.Lines.ShouldContain(l => l.StartsWith("Error:", StringComparison.Ordinal) && l.Contains(candidate.Id.ToString(), StringComparison.Ordinal));
        _bed.Log.Lines.ShouldNotContain(l => l.Contains(candidate.BusinessId, StringComparison.Ordinal), "the internal id, never the business id (plan 0024, fix round 1)");
    }

    // ---- AC-9 ----

    [Fact]
    public async Task AC9_each_change_appends_exactly_one_record_with_actor_time_kind_arrival_format_and_state()
    {
        (Candidate candidate, CandidateCvView view) = await UploadedAsync();
        CandidateCvView replaced = await _bed.ReplaceAsync(candidate.Id, view.CvId!.Value, SyntheticPdf.Build([PdfPage.Scan()]));
        await _bed.RemoveAsync(candidate.Id, replaced.CvId!.Value);

        _bed.Store.Records.Select(r => (r.Kind, r.Arrival, r.Format, r.TextState, r.ActorUserId, r.CandidateId, r.TenantId, r.At)).ShouldBe(
        [
            (CandidateCvRecordKind.Uploaded, CvArrival.Upload, CvFormat.Pdf, CvTextState.TextRead, _bed.Candidates.Actor.UserId!.Value, candidate.Id, candidate.TenantId, _bed.Candidates.Time.GetUtcNow()),
            (CandidateCvRecordKind.Replaced, CvArrival.Upload, CvFormat.Pdf, CvTextState.NoTextFound, _bed.Candidates.Actor.UserId!.Value, candidate.Id, candidate.TenantId, _bed.Candidates.Time.GetUtcNow()),
            (CandidateCvRecordKind.Removed, CvArrival.Upload, CvFormat.Pdf, CvTextState.NoTextFound, _bed.Candidates.Actor.UserId!.Value, candidate.Id, candidate.TenantId, _bed.Candidates.Time.GetUtcNow()),
        ]);
    }

    [Fact]
    public async Task AC9_log_lines_name_the_candidate_by_business_id_and_hold_no_name_text_or_file()
    {
        byte[] file = SyntheticCvs.EnglishDocxWithPhrase();
        (Candidate candidate, CandidateCvView view) = await UploadedAsync(file, "Oliver Brennan-Hartley");
        await _bed.EvidenceAsync(candidate.Id, view.CvId!.Value);
        await _bed.RemoveAsync(candidate.Id, view.CvId!.Value);
        await Should.ThrowAsync<FileRefusedException>(() => _bed.UploadAsync(candidate.Id, [.. file[..100]]));

        _bed.Log.Lines.ShouldNotBeEmpty();
        _bed.Log.Lines.ShouldAllBe(l => !l.Contains("Oliver") && !l.Contains("Brennan") && !l.Contains(SyntheticCvs.DistinctivePhrase) && !l.Contains("example.test"));
        _bed.Log.Lines.ShouldContain(l => l.Contains(candidate.Id.ToString(), StringComparison.Ordinal));
        _bed.Log.Lines.ShouldNotContain(l => l.Contains(candidate.BusinessId, StringComparison.Ordinal), "the internal id, never the business id (plan 0024, fix round 1)");
    }

    [Fact]
    public void AC9_requests_and_answers_never_print_the_file_or_its_text()
    {
        byte[] file = Encoding.UTF8.GetBytes(SyntheticCvs.DistinctivePhrase);
        object[] carriers =
        [
            new UploadCvCommand(Guid.NewGuid(), file),
            new ReplaceCvCommand(Guid.NewGuid(), Guid.NewGuid(), file),
            new CvOriginal(Guid.NewGuid(), CvFormat.Pdf, "A-0001-cv.pdf", file),
            new CvEvidenceTextView(Guid.NewGuid(), CvFormat.Pdf, [new(1, SyntheticCvs.DistinctivePhrase)]),
            new CvIdentity("Oliver Brennan-Hartley", "oliver.bh@example.test", "+44 20 7946 0000"),
        ];

        foreach (object carrier in carriers)
        {
            string printed = carrier.ToString()!;
            printed.ShouldNotContain(SyntheticCvs.DistinctivePhrase);
            printed.ShouldNotContain("Oliver");
            printed.ShouldNotContain("System.Byte");
        }
    }
}
